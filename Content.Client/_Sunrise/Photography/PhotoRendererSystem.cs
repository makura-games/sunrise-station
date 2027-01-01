using System.IO;
using System.Numerics;
using Content.Shared._Sunrise.Photography;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Client._Sunrise.Photography;

public sealed partial class PhotoRendererSystem : EntitySystem
{
    [Dependency] private IClyde _clyde = default!;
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
            if (scene.AiTiles != null && scene.Grids.Length != 1)
                return true;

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
            viewport.Render();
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
                if (BuildBlindSpots(scene) is { } spans)
                {
                    foreach (var span in spans)
                        screen.DrawRect(span, Color.Black);
                }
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

    // Маска остаётся привязана к гриду в момент съёмки. Растеризуем один раз,
    // чтобы при произвольном повороте и смещении глаза не проступали края спрайтов.
    private static List<UIBox2>? BuildBlindSpots(PhotoSnapshot snapshot)
    {
        if (snapshot.AiTiles == null)
            return null;

        var cells = new HashSet<Vector2i>(snapshot.AiTiles);
        var grid = snapshot.Grids[0];
        var rotation = new Angle(-grid.Rotation);
        var spans = new List<UIBox2>();
        for (var y = 0; y < FrameSize; y++)
        {
            var start = -1;
            for (var x = 0; x <= FrameSize; x++)
            {
                var point = new Vector2(x + 0.5f, FrameSize - y - 0.5f) / EyeManager.PixelsPerMeter;
                var local = rotation.RotateVec(point - grid.Origin);
                if (x < FrameSize && !cells.Contains(new Vector2i((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y))))
                {
                    if (start < 0)
                        start = x;
                    continue;
                }

                if (start < 0)
                    continue;

                spans.Add(new UIBox2(start, y, x, y + 1));
                start = -1;
            }
        }

        return spans;
    }

    private const int FrameSize = PhotoSnapshot.Side * EyeManager.PixelsPerMeter;

    private static Robust.Shared.Graphics.Eye CreateEye(PhotoSnapshot snapshot, MapId mapId)
    {
        return new Robust.Shared.Graphics.Eye
        {
            Position = new MapCoordinates(new Vector2(PhotoSnapshot.HalfSide) + snapshot.ViewerOffset, mapId),
            Offset = -snapshot.ViewerOffset,
            Zoom = Vector2.One,
            DrawFov = snapshot.AiTiles == null,
            DrawLight = true,
        };
    }
}
