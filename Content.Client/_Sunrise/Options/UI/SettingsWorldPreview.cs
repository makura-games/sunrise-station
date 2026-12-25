using Content.Client.Viewport;
using System.Numerics;
using Content.Client._Sunrise.Photography;
using Content.Client._Sunrise.Shaders.PostProcess;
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
    private readonly ScreenPostProcessOverlay? _bloom;
    private IClydeViewport? _viewport;
    private bool _dirty = true;
    internal EntityUid Subject { get; }

    internal EntityUid Neighbor { get; }
    internal EntityUid Structure { get; }

    public SettingsWorldPreview(IEntityManager entities, HumanoidCharacterProfile? profile, bool damage = false)
    {
        _entities = entities;
        MinHeight = DisplayHeight;
        _map = entities.System<SettingsPreviewSystem>().CreateScene(profile, damage, out _mapId,
            out var subject, out var neighbor, out var structure);
        Neighbor = neighbor;
        Structure = structure;
        Subject = subject;
        if (profile == null)
            _bloom = new ScreenPostProcessOverlay();
    }

    public void SetBloom(float value, float threshold, float radius)
    {
        var strength = Math.Clamp(value, 0f, ScreenPostProcessOverlay.MaxBloom);
        if (_bloom == null || (_bloom.Bloom == strength && _bloom.BloomThreshold == threshold && _bloom.BloomRadius == radius))
            return;

        _bloom.Bloom = strength;
        _bloom.BloomThreshold = threshold;
        _bloom.BloomRadius = radius;
        _dirty = true;
    }

    protected override void Draw(IRenderHandle handle)
    {
        if (!_entities.EntityExists(_map))
            return;

        var scale = _bloom == null ? 4f : 2f;
        if (_bloom == null && IoCManager.Resolve<IEyeManager>().MainViewport is ScalingViewport { VisibleInTree: true } main)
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
                Position = new MapCoordinates(0.5f, _bloom == null ? 0.5f + (size.Y / 2f - 18) / EyeManager.PixelsPerMeter : 0.75f, _mapId),
                Zoom = Vector2.One,
                DrawFov = false,
                DrawLight = true,
            };
        }

        // Камера неподвижна. Повторный проход нужен только после изменения освещения.
        if (_dirty)
        {
            _entities.System<PhotoReplaySystem>().RenderFrame(_viewport.Render, _bloom, _bloom?.LightSource);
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
        _bloom?.Dispose();
        if (_entities.EntityExists(_map))
            _entities.DeleteEntity(_map);
        base.ExitedTree();
    }
}
