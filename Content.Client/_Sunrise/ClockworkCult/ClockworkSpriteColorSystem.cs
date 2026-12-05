using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Effects;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>Согласует телепортацию и окаменение, сохраняя исходный цвет один раз на оба эффекта.</summary>
public sealed partial class ClockworkSpriteColorSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    [Dependency] private EntityQuery<ColorFlashEffectComponent> _flashQuery = default!;
    [Dependency] private EntityQuery<ClockworkTeleportChannelingComponent> _teleportQuery = default!;

    public void BeginTeleport(EntityUid uid)
    {
        if (GetState(uid) is not { } state)
            return;
        state.Teleporting = true;
        Apply(uid, state);
    }

    public void EndTeleport(EntityUid uid)
    {
        if (!TryComp<ClockworkSpriteColorComponent>(uid, out var state))
            return;
        state.Teleporting = false;
        Apply(uid, state);
    }

    public void SetPetrified(EntityUid uid, Color color)
    {
        if (GetState(uid) is not { } state)
            return;
        state.Petrified = true;
        state.PetrifiedColor = color;
        Apply(uid, state);
    }

    public void EndPetrified(EntityUid uid)
    {
        if (!TryComp<ClockworkSpriteColorComponent>(uid, out var state))
            return;
        state.Petrified = false;
        Apply(uid, state);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<ClockworkSpriteColorComponent>();
        while (query.MoveNext(out var uid, out var state))
            Apply(uid, state);
    }

    private ClockworkSpriteColorComponent? GetState(EntityUid uid)
    {
        if (!_spriteQuery.TryComp(uid, out var sprite))
            return null;
        if (TryComp<ClockworkSpriteColorComponent>(uid, out var state))
            return state;
        state = AddComp<ClockworkSpriteColorComponent>(uid);
        state.OriginalColor = _flashQuery.TryComp(uid, out var flash) ? flash.Color : sprite.Color;
        return state;
    }

    private void Apply(EntityUid uid, ClockworkSpriteColorComponent state)
    {
        if (!_spriteQuery.TryComp(uid, out var sprite))
            return;

        var color = state.Petrified ? state.PetrifiedColor : state.OriginalColor;
        if (state.Teleporting && _teleportQuery.TryComp(uid, out var teleport))
        {
            var duration = Math.Max(0.01, teleport.Duration.TotalSeconds);
            var progress = (float) Math.Clamp((_timing.CurTime - teleport.StartTime).TotalSeconds / duration, 0, 1);
            color = Color.InterpolateBetween(color, teleport.TargetColor, progress);
        }

        // Активная вспышка рисует свой цвет, но восстанавливает уже согласованный результат.
        if (_flashQuery.TryComp(uid, out var flash))
            flash.Color = color;
        else
            _sprite.SetColor((uid, sprite), color);

        if (!state.Teleporting && !state.Petrified)
            RemComp<ClockworkSpriteColorComponent>(uid);
    }
}
