using System.Numerics;
using Content.Shared.DoAfter;
using Content.Shared.Follower.Components;
using Content.Shared.Ghost.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Utility;

namespace Content.Client.DoAfter;

public sealed partial class DoAfterOverlay
{
    private static readonly TimeSpan ObserverFadeDuration = TimeSpan.FromSeconds(0.5);

    private static bool ShouldShowObserverAnimation(Content.Shared.DoAfter.DoAfter doAfter)
    {
        // Учитываем время, уже прошедшее до последней смены скорости действия.
        var elapsed = (doAfter.ProgressUpdateTime ?? doAfter.StartTime) - doAfter.StartTime;
        var remaining = doAfter.Args.Delay - doAfter.ProgressAtUpdate;
        return remaining.TotalSeconds >= (1 - elapsed.TotalSeconds) * doAfter.ProgressSpeed;
    }

    private EntityUid? GetObservedTarget(EntityUid? viewer)
        => _entManager.HasComponent<GhostComponent>(viewer)
           && _entManager.TryGetComponent<FollowerComponent>(viewer, out var follower)
            ? follower.Following
            : null;

    private float DrawObserverAnimation(
        DrawingHandleWorld handle,
        Entity<SpriteComponent> performer,
        Content.Shared.DoAfter.DoAfter doAfter,
        SpriteSpecifier.Rsi animation,
        TimeSpan time,
        float offset)
    {
        var elapsed = time - doAfter.StartTime;
        var ended = doAfter.CancelledTime ?? SharedDoAfterSystem.GetCompletionTime(doAfter);
        var fadeInTime = ended - doAfter.StartTime ?? elapsed;
        var opacity = (float) Math.Clamp(fadeInTime / ObserverFadeDuration, 0.0, 1.0);
        if (ended is { } end)
            opacity *= (float) Math.Clamp(1 - (time - end) / ObserverFadeDuration, 0.0, 1.0);

        if (opacity <= 0f)
            return 0f;

        var state = _sprite.GetState(animation);
        var texture = GetObserverTexture(state, elapsed);
        var height = MathF.Max(1f, _sprite.GetLocalBounds(performer).Height);
        var bottom = height / 2f + offset / EyeManager.PixelsPerMeter;
        var position = new Vector2(-texture.Width / 2f / EyeManager.PixelsPerMeter, bottom);
        handle.UseShader(_unshadedShader);
        handle.DrawTexture(texture, position, Color.White.WithAlpha(performer.Comp.Color.A * opacity));
        if (performer.Comp.Color.A > 0)
            RecordPopupBounds(performer.Owner, handle.GetTransform(), position, texture);
        handle.UseShader(null);
        return texture.Height;
    }

    private static Texture GetObserverTexture(RSI.State state, TimeSpan elapsed)
    {
        if (!state.IsAnimated || state.AnimationLength <= 0f)
            return state.Frame0;

        var progress = (float) (Math.Max(elapsed.TotalSeconds, 0.0) % state.AnimationLength);
        var frame = 0;
        while (frame < state.DelayCount - 1 && progress >= state.GetDelay(frame))
        {
            progress -= state.GetDelay(frame);
            frame++;
        }

        return state.GetFrame(RsiDirection.South, frame);
    }
}
