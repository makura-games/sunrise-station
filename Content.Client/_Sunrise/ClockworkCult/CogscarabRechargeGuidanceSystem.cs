using Robust.Client.Graphics;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Управляет личным оверлеем скарабея для поиска зарядного маяка.
/// </summary>
public sealed partial class CogscarabRechargeGuidanceSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new CogscarabRechargeOverlay());
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<CogscarabRechargeOverlay>();
        base.Shutdown();
    }
}
