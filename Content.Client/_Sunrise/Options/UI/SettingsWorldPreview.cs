using Content.Client.Viewport;
using System.Numerics;
using Robust.Shared.Timing;
using Content.Client._Sunrise.Shaders.Bloom;
using Content.Shared.Preferences;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Map;

namespace Content.Client._Sunrise.Options.UI;

internal sealed class SettingsWorldPreview : Control
{
    internal const int DisplayHeight = 240;
    internal Matrix3x2 Projection { get; private set; }
    internal Vector2 WorldToPreview(Vector2 position) => Vector2.Transform(position, Projection);
    internal Vector2 PositionOf(EntityUid entity) => _entities.System<SharedTransformSystem>().GetWorldPosition(entity);
    private Vector2i _renderSize;
    private readonly IEntityManager _entities;
    private readonly EntityUid _map;
    private readonly MapId _mapId;
    private readonly LightingOverlaySystem _lighting;
    private readonly bool _hasBloom;
    private IClydeViewport? _viewport;
    private const float PreviewInterval = 1f / 30f;
    private float _elapsed;
    private bool _dirty = true;
    internal EntityUid Subject { get; }

    internal EntityUid Neighbor { get; }
    internal EntityUid Structure { get; }

    public SettingsWorldPreview(IEntityManager entities, HumanoidCharacterProfile? profile = null, bool damage = false)
    {
        _entities = entities;
        MinHeight = DisplayHeight;
        _map = entities.System<SettingsPreviewSystem>().CreateScene(profile, damage, out _mapId,
            out var subject, out var neighbor, out var structure);
        Neighbor = neighbor;
        Structure = structure;
        Subject = subject;
        _lighting = entities.System<LightingOverlaySystem>();
        _hasBloom = profile == null;
        if (_hasBloom)
            _lighting.SetPreviewStrength(_mapId, 0f);
    }

    public void SetStrength(float value)
    {
        if (_hasBloom && _lighting.SetPreviewStrength(_mapId, value))
            _dirty = true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!_hasBloom || !VisibleInTree)
            return;

        _elapsed += args.DeltaSeconds;
        if (_elapsed < PreviewInterval)
            return;

        _entities.System<SettingsPreviewSystem>().UpdateSceneSprites(Subject);
        _elapsed %= PreviewInterval;
        _dirty = true;
    }

    protected override void Draw(IRenderHandle handle)
    {
        if (!_entities.EntityExists(_map))
            return;

        var scale = _hasBloom ? Math.Max(Width / 20f, DisplayHeight / 7f) / EyeManager.PixelsPerMeter : 4f;
        if (!_hasBloom && IoCManager.Resolve<IEyeManager>().MainViewport is ScalingViewport { VisibleInTree: true } main)
        {
            var axis = Vector2.TransformNormal(Vector2.UnitX, main.GetWorldToScreenMatrix());
            scale = Math.Clamp(axis.Length() / (EyeManager.PixelsPerMeter * UIScale), 2f, 5f);
        }

        var size = new Vector2i(Math.Max(1, (int) MathF.Round(Width / scale)), (int) MathF.Round(DisplayHeight / scale));
        if (_viewport == null || _renderSize != size)
        {
            _viewport?.Dispose();
            _renderSize = size;
            _dirty = true;
            _viewport = IoCManager.Resolve<IClyde>().CreateViewport(size, "SunriseSettings");
            _viewport.AutomaticRender = false;
            _viewport.ClearColor = Color.Black;
            _viewport.Eye = new Robust.Shared.Graphics.Eye
            {
                Position = _hasBloom
                    ? new MapCoordinates(SettingsPreviewSystem.BarCenter, _mapId)
                    : new MapCoordinates(0.5f, 0.5f + (size.Y / 2f - 18) / EyeManager.PixelsPerMeter, _mapId),
                Zoom = Vector2.One,
                DrawFov = _hasBloom,
                DrawLight = true,
            };
        }

        if (_dirty)
        {
            _viewport.Render();
            _dirty = false;
        }

        Projection = _viewport.GetWorldToLocalMatrix() *
            Matrix3x2.CreateScale((float) PixelWidth / size.X, (float) PixelHeight / size.Y);
        handle.DrawingHandleScreen.DrawTextureRect(_viewport.RenderTarget.Texture,
            UIBox2.FromDimensions(Vector2.Zero, PixelSize));
    }

    protected override void ExitedTree()
    {
        _viewport?.Dispose();
        if (_hasBloom)
            _lighting.RemovePreview(_mapId);
        if (_entities.EntityExists(_map))
            _entities.DeleteEntity(_map);
        base.ExitedTree();
    }
}
