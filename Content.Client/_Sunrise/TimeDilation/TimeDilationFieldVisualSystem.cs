using Robust.Client.Graphics;

namespace Content.Client._Sunrise.TimeDilation;

public sealed partial class TimeDilationFieldVisualSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    private TimeDilationFieldOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new TimeDilationFieldOverlay();
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay(_overlay);
        _overlay.Dispose();
        base.Shutdown();
    }
}
