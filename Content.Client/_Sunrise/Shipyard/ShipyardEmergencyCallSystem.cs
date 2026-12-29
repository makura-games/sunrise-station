using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Shipyard;

public sealed partial class ShipyardEmergencyCallSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new ShipyardEmergencyCallOverlay(EntityManager, _timing));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<ShipyardEmergencyCallOverlay>();
        base.Shutdown();
    }
}
