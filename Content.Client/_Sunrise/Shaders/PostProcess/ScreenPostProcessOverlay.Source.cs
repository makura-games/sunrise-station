using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;

namespace Content.Client._Sunrise.Shaders.PostProcess;

public sealed partial class ScreenPostProcessOverlay
{
    // Индикаторы рисуются после спрайтов, но до маски обзора движка.
    // Сохраняем цвет мира до индикаторов и отдельную маску видимости источников.
    private sealed class LightSourceOverlay : Overlay
    {
        private readonly ScreenPostProcessOverlay _post;

        public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

        public LightSourceOverlay(ScreenPostProcessOverlay post)
        {
            ZIndex = -130;
            _post = post;
        }

        protected override bool BeforeDraw(in OverlayDrawArgs args)
        {
            return args.MapId != MapId.Nullspace && _post.IsLit(args) &&
                   (_post.Bloom > 0f || _post.Gloss > 0f ||
                    _post.GiEnabled && _post.GiSurfaceColor && _post.IsMainEye(args));
        }

        protected override void Draw(in OverlayDrawArgs args) => _post.CaptureWorld(args);
    }

    private void CaptureWorld(in OverlayDrawArgs args)
    {
        var viewport = args.Viewport;
        var eye = viewport.Eye!;
        var res = _resources.GetForViewport(viewport, static _ => new CachedResources());
        if (res.World?.Size != viewport.Size)
        {
            res.World?.Dispose();
            res.World = _clyde.CreateRenderTarget(viewport.Size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
                name: "sunrise-world-light-source");
        }

        var handle = args.WorldHandle;
        var bounds = args.WorldBounds;
        bounds.GetCorners(out var bottomLeft, out var bottomRight, out _, out var topLeft);
        _sourceShader.SetParameter("SCREEN_TEXTURE", viewport.RenderTarget.Texture);
        _sourceShader.SetParameter("FOV_TEXTURE", viewport.FovRenderTarget.Texture);
        _sourceShader.SetParameter("fovEnabled", eye.DrawFov && _lightManager.DrawHardFov ? 1f : 0f);
        _sourceShader.SetParameter("origin", bottomLeft - eye.Position.Position);
        _sourceShader.SetParameter("axisX", bottomRight - bottomLeft);
        _sourceShader.SetParameter("axisY", topLeft - bottomLeft);

        var matrix = res.World.GetWorldToLocalMatrix(eye, viewport.RenderScale);
        handle.RenderInRenderTarget(res.World, () =>
        {
            handle.SetTransform(matrix);
            handle.UseShader(_sourceShader);
            handle.DrawRect(bounds.Enlarged(1f), Color.White);
        }, Color.Black);

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
        res.WorldFrame = _timing.CurFrame;
        res.WorldMap = args.MapId;
    }
}
