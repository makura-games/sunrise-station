using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Shaders.PostProcess;

// Маска стен для мягкого края обзора. Чернота за стеной начинается на её дальней грани, и растушёвка
// ложилась бы на саму стену полосами, поэтому стены из неё исключаются по точной геометрии окклюдеров.
public sealed partial class ScreenPostProcessOverlay
{
    private static readonly ProtoId<ShaderPrototype> WallMaskShader = "unshaded";

    private ShaderInstance _wallMaskShader = default!;
    private OccluderPolygonBatch _wallOccluders = default!;

    private void InitializeFov()
    {
        _wallMaskShader = _proto.Index(WallMaskShader).Instance();
        _wallOccluders = new OccluderPolygonBatch(_entMan);
    }

    private Texture DrawWallMask(in OverlayDrawArgs args)
    {
        var viewport = args.Viewport;
        var size = viewport.Size;

        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());
        if (res.Walls?.Size != size)
        {
            res.Walls?.Dispose();
            res.Walls = _clyde.CreateRenderTarget(size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8),
                name: "sunrise-fov-walls");
        }

        var target = res.Walls;
        var matrix = target.GetWorldToLocalMatrix(viewport.Eye!, viewport.RenderScale);
        var handle = args.WorldHandle;
        var mapId = args.MapId;
        var bounds = args.WorldAABB;

        handle.RenderInRenderTarget(target,
            () =>
            {
                handle.UseShader(_wallMaskShader);
                _wallOccluders.Draw(handle, mapId, bounds, matrix);
            },
            Color.Black);

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
        return target.Texture;
    }
}
