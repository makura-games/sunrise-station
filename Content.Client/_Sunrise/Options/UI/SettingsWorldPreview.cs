using System.Numerics;
using Content.Client._Sunrise.Shaders.Bloom;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Options.UI;

internal sealed class SettingsWorldPreview : Control
{
    internal const int DisplayHeight = 240;
    private Vector2i _renderSize;
    private readonly IEntityManager _entities;
    private readonly EntityUid _map;
    private readonly MapId _mapId;
    private readonly PointLightingOverlay _bloom;
    private IClydeViewport? _viewport;
    internal EntityUid Subject { get; }
    private const float PreviewInterval = 1f / 30f;
    private float _elapsed;
    private bool _dirty = true;

    public SettingsWorldPreview(IEntityManager entities)
    {
        _entities = entities;
        MinHeight = DisplayHeight;
        _map = entities.System<SettingsPreviewSystem>().CreateScene(out _mapId, out var subject);
        Subject = subject;
        _bloom = entities.System<LightingOverlaySystem>().CreateOverlay(0f);
    }

    public void SetStrength(float value)
    {
        var strength = Math.Clamp(value, 0f, 1f);
        if (_bloom.BloomStrength == strength)
            return;

        _bloom.BloomStrength = strength;
        _dirty = true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _entities.System<SettingsPreviewSystem>().UpdateSceneSprites(Subject);
        _elapsed += args.DeltaSeconds;
        if (_elapsed < PreviewInterval)
            return;

        _elapsed %= PreviewInterval;
        _dirty = true;
    }

    protected override void Draw(IRenderHandle handle)
    {
        if (!_entities.EntityExists(_map))
            return;

        var scale = Math.Max(Width / 20f, DisplayHeight / 7f) / EyeManager.PixelsPerMeter;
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
                Position = new MapCoordinates(SettingsPreviewSystem.BarCenter, _mapId),
                Zoom = Vector2.One,
                DrawFov = true,
                DrawLight = true,
            };
        }

        if (_dirty)
        {
            _entities.System<SettingsPreviewSystem>().RenderFrame(_viewport.Render, _bloom);
            _dirty = false;
        }

        handle.DrawingHandleScreen.DrawTextureRect(_viewport.RenderTarget.Texture,
            UIBox2.FromDimensions(Vector2.Zero, PixelSize));
    }

    protected override void ExitedTree()
    {
        _viewport?.Dispose();
        _bloom.Dispose();
        if (_entities.EntityExists(_map))
            _entities.DeleteEntity(_map);
        base.ExitedTree();
    }
}
