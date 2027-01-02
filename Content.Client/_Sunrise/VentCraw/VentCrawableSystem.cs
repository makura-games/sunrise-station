using Content.Client.SubFloor;
using Content.Shared._Sunrise.VentCraw;
using Content.Shared._Sunrise.VentCraw.Components;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Player;

namespace Content.Client._Sunrise.VentCraw;

public sealed partial class VentCrawableSystem : SharedVentCrawableSystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SubFloorHideSystem _subFloor = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    /// <inheritdoc/>
    public override void Shutdown()
    {
        _overlays.RemoveOverlay<VentCrawOverlay>();
        base.Shutdown();
    }

    [SubscribeLocalEvent]
    private void OnDetached(LocalPlayerDetachedEvent args)
    {
        SetLocalVisibility(false);
    }

    [SubscribeLocalEvent]
    private void OnAttached(Entity<BeingVentCrawComponent> ent, ref LocalPlayerAttachedEvent args)
    {
        SetLocalVisibility(true);
    }

    /// <inheritdoc/>
    protected override void OnVisibilityChanged(EntityUid uid, bool visible)
    {
        if (_player.LocalEntity == uid)
            SetLocalVisibility(visible);
    }

    private void SetLocalVisibility(bool visible)
    {
        _subFloor.ShowVentPipe = visible;
        if (_overlays.HasOverlay<VentCrawOverlay>() == visible)
            return;

        if (visible)
            _overlays.AddOverlay(new VentCrawOverlay());
        else
            _overlays.RemoveOverlay<VentCrawOverlay>();
    }

    /// <inheritdoc/>
    protected override bool ShouldSimulate(EntityUid uid)
    {
        return TryComp<BeingVentCrawComponent>(_player.LocalEntity, out var passenger) && passenger.Holder == uid;
    }
}
