using Content.Client.Graphics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client.Light;

/// <summary>
/// Essentially handles blurring for content-side light overlays.
/// </summary>
public sealed partial class LightBlurOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.BeforeLighting;

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IOverlayManager _overlay = default!;

    public const int ContentZIndex = TileEmissionOverlay.ContentZIndex + 1;

    private readonly OverlayResourceCache<CachedResources> _resources = new();

    public LightBlurOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = ContentZIndex;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye == null)
            return;

        var beforeOverlay = _overlay.GetOverlay<BeforeLightTargetOverlay>();
        var beforeLightRes = beforeOverlay.GetCachedForViewport(args.Viewport);
        var res = _resources.GetForViewport(args.Viewport, static _ => new CachedResources());

        var size = beforeLightRes.EnlargedLightTarget.Size;

        if (res.BlurTarget?.Size != size)
        {
            res.BlurTarget = _clyde
                .CreateRenderTarget(size, new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "enlarged-light-blur");
        }

        // Sunrise edit start - при эмуляции sRGB Clyde определяет формат вывода по активной цели
        var target = beforeLightRes.EnlargedLightTarget;
        var viewport = args.Viewport;
        args.WorldHandle.RenderInRenderTarget(target,
            () => _clyde.BlurRenderTarget(viewport, target, res.BlurTarget, viewport.Eye, 14f * 5f),
            null);
        // Sunrise edit end
    }

    protected override void DisposeBehavior()
    {
        _resources.Dispose();

        base.DisposeBehavior();
    }

    private sealed class CachedResources : IDisposable
    {
        public IRenderTarget? BlurTarget;

        public void Dispose()
        {
            BlurTarget?.Dispose();
        }
    }
}
