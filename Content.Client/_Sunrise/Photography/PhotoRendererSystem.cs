using System.IO;
using System.Linq;
using System.Numerics;
using Content.Client.Decals.Overlays;
using Content.Client.Light;
using Content.Client.Parallax;
using Content.Shared._Sunrise.Photography;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Client._Sunrise.Photography;

public sealed partial class PhotoRendererSystem : EntitySystem
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private PhotoReplaySystem _replay = default!;
    [Dependency] private IRobustSerializer _serializer = default!;

    private bool _rendered;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _rendered = false;
    }

    // За кадр восстанавливаем не больше одной карты. Остальные видимые миниатюры дождутся следующей отрисовки.
    internal bool TryRender(IRenderHandle handle, byte[] data, out IRenderTexture? frame)
    {
        frame = null;
        if (_rendered)
            return false;

        _rendered = true;
        EntityUid? map = null;
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            var scene = _serializer.Deserialize<PhotoSnapshot>(stream);
            map = _replay.Restore(scene, out var mapId);
            if (map == null)
                return true;

            // В область расчёта теней включаем наблюдателя, на фото выводим только центральные 3×3.
            var offset = Vector2.Min(Vector2.Abs(scene.ViewerOffset), new Vector2(PhotoAim.MaxDistance)) * EyeManager.PixelsPerMeter;
            var padding = new Vector2i((int) MathF.Ceiling(offset.X), (int) MathF.Ceiling(offset.Y));
            var size = new Vector2i(FrameSize, FrameSize) + padding * 2;
            using var viewport = _clyde.CreateViewport(size, "PhotoReplay");
            viewport.AutomaticRender = false;
            viewport.ClearColor = Color.Black;
            viewport.Eye = CreateEye(scene, mapId);
            RenderFrame(viewport.Render);
            frame = _clyde.CreateRenderTarget(new Vector2i(FrameSize, FrameSize),
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb, false), name: "PhotoFrame");
            handle.RenderInRenderTarget(frame, () =>
            {
                handle.SetScissor(null);
                var screen = handle.DrawingHandleScreen;
                screen.SetTransform(Matrix3x2.Identity);
                screen.DrawTextureRectRegion(viewport.RenderTarget.Texture,
                    UIBox2.FromDimensions(Vector2.Zero, new Vector2(FrameSize)),
                    UIBox2.FromDimensions((Vector2) padding, new Vector2(FrameSize)));
            }, Color.Black);
        }
        catch (Exception e)
        {
            frame?.Dispose();
            frame = null;
            Log.Error($"Photo rendering failed: {e}");
        }
        finally
        {
            if (map is { } uid)
                QueueDel(uid);
        }

        return true;
    }

    private const int FrameSize = PhotoSnapshot.Side * EyeManager.PixelsPerMeter;

    private static Robust.Shared.Graphics.Eye CreateEye(PhotoSnapshot snapshot, MapId mapId)
    {
        return new Robust.Shared.Graphics.Eye
        {
            Position = new MapCoordinates(new Vector2(PhotoSnapshot.HalfSide) + snapshot.ViewerOffset, mapId),
            Offset = -snapshot.ViewerOffset,
            Zoom = Vector2.One,
            DrawFov = true,
            DrawLight = true,
        };
    }

    // У Clyde общий список для всех видов. Рисуем только сохранённый мир, без слоёв
    // наблюдателя. Декали, фон и освещение движок тоже проводит через Overlay.
    private void RenderFrame(Action render)
    {
        const OverlaySpace screen = OverlaySpace.ScreenSpace | OverlaySpace.ScreenSpaceBelowWorld;
        var hidden = _overlays.AllOverlays.Where(overlay =>
            (overlay.Space & ~screen) != 0 &&
            overlay is not (DecalOverlay or ParallaxOverlay or RoofOverlay or TileEmissionOverlay
                or BeforeLightTargetOverlay or LightBlurOverlay or AfterLightTargetOverlay)).ToArray();
        try
        {
            foreach (var overlay in hidden)
                _overlays.RemoveOverlay(overlay);
            render();
        }
        finally
        {
            foreach (var overlay in hidden)
                _overlays.AddOverlay(overlay);
        }
    }
}
