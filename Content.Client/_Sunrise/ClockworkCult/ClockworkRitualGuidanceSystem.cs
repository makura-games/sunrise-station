using Robust.Client.Graphics;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Управляет личным оверлеем временного наведения к ритуальной зоне.
/// </summary>
public sealed partial class ClockworkRitualGuidanceSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new ClockworkRitualGuidanceOverlay());
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<ClockworkRitualGuidanceOverlay>();
        base.Shutdown();
    }
}
