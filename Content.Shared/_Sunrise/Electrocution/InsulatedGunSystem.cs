using Content.Shared._Sunrise.Weapons.Ranged;
using Content.Shared.Electrocution;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared._Sunrise.Electrocution;

public sealed partial class InsulatedGunSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<InsulatedComponent, InventoryRelayedEvent<ShotAttemptedEvent>>(OnShootAttempted);
        SubscribeLocalEvent<ThickFingersComponent, ShotAttemptedEvent>(OnThickFingersShootAttempted);
    }

    private void OnShootAttempted(
        Entity<InsulatedComponent> ent,
        ref InventoryRelayedEvent<ShotAttemptedEvent> args)
    {
        if (ent.Comp.PreventOperatingGuns)
            BlockStandardTrigger(ref args.Args);
    }

    private void OnThickFingersShootAttempted(Entity<ThickFingersComponent> ent, ref ShotAttemptedEvent args)
    {
        if (ent.Owner == args.User)
            BlockStandardTrigger(ref args);
    }

    private void BlockStandardTrigger(ref ShotAttemptedEvent args)
    {
        if (args.Cancelled || args.Used.Comp.BigTrigger)
            return;

        args.Cancel();
        if (args.ServerTriggerGuardPopup)
        {
            if (_net.IsServer)
                _popup.PopupEntity(Loc.GetString("gun-Insulated-gloves"), args.User, args.User);

            return;
        }

        if (_net.IsServer)
            return;

        var blocked = new TriggerGuardShotBlockedEvent(args.User, args.Used.Comp.UseKey);
        RaiseLocalEvent(ref blocked);
    }
}

[ByRefEvent]
public readonly record struct TriggerGuardShotBlockedEvent(EntityUid User, bool PrimaryFire);
