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

    private readonly IEntityManager _entity;
    private readonly IGameTiming _timing;
    private readonly SpriteSystem _sprite;
    private readonly TransformSystem _transform;
    private readonly ShaderInstance _unshadedShader;
    private readonly Texture _baseTexture;
    private readonly Texture[] _progressTextures;
    private readonly SpriteSpecifier.Rsi _interruptedSprite;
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
            if (progress.State == SunriseLatheProgressState.Idle ||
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

            if (progress.State == SunriseLatheProgressState.Running)
                handle.DrawTexture(_baseTexture, position);

            var texture = progress.State == SunriseLatheProgressState.Interrupted
                ? _sprite.GetFrame(_interruptedSprite, _frameTime)
                : _progressTextures[GetProgressStep(progress)];
            handle.DrawTexture(texture, position);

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
}
