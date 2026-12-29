using Content.Shared.Electrocution;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Electrocution;

public sealed partial class InsulatedGunSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan PopupCooldown = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<InsulatedComponent, InventoryRelayedEvent<ShotAttemptedEvent>>(OnShootAttempted);
    }

    private void OnShootAttempted(
        Entity<InsulatedComponent> ent,
        ref InventoryRelayedEvent<ShotAttemptedEvent> args)
    {
        if (args.Args.Cancelled || !ent.Comp.PreventOperatingGuns || args.Args.Used.Comp.BigTrigger)
            return;

        args.Args.Cancel();
        if (!_timing.IsFirstTimePredicted || _timing.CurTime < ent.Comp.NextGunPopup)
            return;

        ent.Comp.NextGunPopup = _timing.CurTime + PopupCooldown;
        _popup.PopupEntity(Loc.GetString("gun-insulated-gloves"), args.Args.User, args.Args.User);
    }
}
