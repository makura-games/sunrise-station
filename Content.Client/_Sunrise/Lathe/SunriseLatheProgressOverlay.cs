using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._Sunrise.Lathe;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Lathe;

public sealed class SunriseLatheProgressOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> UnshadedShader = "unshaded";
    private static readonly ResPath ProgressRsi = new("/Textures/_Sunrise/Interface/Machines/mechanical_progress_bar.rsi");
    // В кадре 32×64 видимая полоска заканчивается на 15-м пикселе сверху.
    private const float TransparentPixelsBelowBar = 49f;
    private static readonly string[] ProgressStates =
    [
        "progress_0",
        "progress_10",
        "progress_20",
        "progress_30",
        "progress_40",
        "progress_50",
        "progress_60",
        "progress_70",
        "progress_80",
        "progress_90",
        "progress_100",
    ];
    private static readonly TimeSpan FadeDuration = TimeSpan.FromSeconds(0.2f);
    private static readonly TimeSpan InterruptionTransitionDuration = TimeSpan.FromSeconds(0.2f);

    private readonly IEntityManager _entity;
    private readonly IGameTiming _timing;
    private readonly SpriteSystem _sprite;
    private readonly TransformSystem _transform;
    private readonly ShaderInstance _unshadedShader;
    private readonly Texture _baseTexture;
    private readonly Texture[] _progressTextures;
    private readonly SpriteSpecifier.Rsi _interruptedSprite;
    private readonly Dictionary<EntityUid, ProgressVisualState> _visualStates = new();
    private readonly List<EntityUid> _removeVisualStates = new();
    private TimeSpan _frameTime;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public SunriseLatheProgressOverlay(
        IEntityManager entity,
        SpriteSystem sprite,
        IGameTiming timing,
        IPrototypeManager prototype)
    {
        _entity = entity;
        _timing = timing;
        _sprite = sprite;
        _transform = entity.System<TransformSystem>();
        _unshadedShader = prototype.Index(UnshadedShader).Instance();

        var baseSprite = new SpriteSpecifier.Rsi(ProgressRsi, "base");
        _baseTexture = _sprite.Frame0(baseSprite);
        _progressTextures = ProgressStates
            .Select(state => _sprite.Frame0(new SpriteSpecifier.Rsi(ProgressRsi, state)))
            .ToArray();
        _interruptedSprite = new SpriteSpecifier.Rsi(ProgressRsi, "production_interrupted");
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _frameTime = _timing.CurTime;

        foreach (var visualState in _visualStates.Values)
        {
            visualState.TargetAlpha = 0f;
            visualState.TargetInterruption = 0f;
        }

        var query = _entity.AllEntityQueryEnumerator<SunriseLatheProgressComponent>();
        while (query.MoveNext(out var uid, out var progress))
        {
            if (progress.State == SunriseLatheProgressState.Idle && !_visualStates.ContainsKey(uid))
                continue;

            var visualState = GetVisualState(uid);
            visualState.TargetAlpha = progress.State == SunriseLatheProgressState.Idle ? 0f : 1f;

            if (progress.State == SunriseLatheProgressState.Interrupted)
            {
                visualState.WasInterrupted = true;
                visualState.TargetInterruption = 1f;
            }

            if (progress.State == SunriseLatheProgressState.Running)
            {
                visualState.WasInterrupted = false;
                visualState.LastProgressStep = GetProgressStep(progress);
            }

            if (progress.State == SunriseLatheProgressState.Idle && visualState.WasInterrupted)
                visualState.TargetInterruption = 1f;
        }

        var delta = args.DeltaSeconds;
        _removeVisualStates.Clear();
        foreach (var (uid, visualState) in _visualStates)
        {
            visualState.Alpha = MoveTowards(visualState.Alpha, visualState.TargetAlpha, delta / (float) FadeDuration.TotalSeconds);
            visualState.Interruption = MoveTowards(
                visualState.Interruption,
                visualState.TargetInterruption,
                delta / (float) InterruptionTransitionDuration.TotalSeconds);

            if (visualState.Alpha <= 0f && visualState.TargetAlpha <= 0f)
                _removeVisualStates.Add(uid);
        }

        foreach (var uid in _removeVisualStates)
            _visualStates.Remove(uid);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var eyeRotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var rotationMatrix = Matrix3Helpers.CreateRotation(-eyeRotation);
        var transforms = _entity.GetEntityQuery<TransformComponent>();
        var query = _entity.AllEntityQueryEnumerator<SunriseLatheProgressComponent, SpriteComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var progress, out var sprite, out var xform))
        {
            if (!_visualStates.TryGetValue(uid, out var visualState) || visualState.Alpha <= 0f ||
                xform.MapID != args.MapId ||
                !sprite.Visible)
                continue;

            var worldPosition = _transform.GetWorldPosition(xform, transforms);
            var localBounds = _sprite.GetLocalBounds((uid, sprite));
            if (!args.WorldAABB.Enlarged(5f).Contains(worldPosition))
                continue;

            var worldMatrix = Matrix3Helpers.CreateTranslation(worldPosition);
            handle.SetTransform(Matrix3x2.Multiply(rotationMatrix, worldMatrix));
            var position = new Vector2(
                sprite.Offset.X - _baseTexture.Width / 2f / EyeManager.PixelsPerMeter,
                sprite.Offset.Y + localBounds.Height / 2f + 0.05f - TransparentPixelsBelowBar / EyeManager.PixelsPerMeter);

            handle.UseShader(_unshadedShader);

            var progressAlpha = visualState.Alpha * (1f - visualState.Interruption);
            if (progressAlpha > 0f)
            {
                var color = Color.White.WithAlpha(progressAlpha);
                handle.DrawTexture(_baseTexture, position, color);
                handle.DrawTexture(_progressTextures[visualState.LastProgressStep], position, color);
            }

            var interruptionAlpha = visualState.Alpha * visualState.Interruption;
            if (interruptionAlpha > 0f)
            {
                var texture = _sprite.GetFrame(_interruptedSprite, _frameTime);
                handle.DrawTexture(texture, position, Color.White.WithAlpha(interruptionAlpha));
            }

            handle.UseShader(null);
        }
        handle.SetTransform(Matrix3x2.Identity);
    }

    private int GetProgressStep(SunriseLatheProgressComponent progress)
    {
        var duration = progress.EndTime - progress.StartTime;
        if (duration <= TimeSpan.Zero)
            return _progressTextures.Length - 1;

        var elapsed = _frameTime - progress.StartTime;
        var ratio = Math.Clamp(elapsed.TotalSeconds / duration.TotalSeconds, 0d, 1d);
        return (int) Math.Floor(ratio * (_progressTextures.Length - 1));
    }

    private ProgressVisualState GetVisualState(EntityUid uid)
    {
        if (!_visualStates.TryGetValue(uid, out var visualState))
        {
            visualState = new ProgressVisualState();
            _visualStates.Add(uid, visualState);
        }

        return visualState;
    }

    private static float MoveTowards(float current, float target, float amount)
    {
        if (Math.Abs(target - current) <= amount)
            return target;

        return current + Math.Sign(target - current) * amount;
    }

    private sealed class ProgressVisualState
    {
        public float Alpha;
        public float TargetAlpha;
        public float Interruption;
        public float TargetInterruption;
        public int LastProgressStep;
        public bool WasInterrupted;
    }
}
