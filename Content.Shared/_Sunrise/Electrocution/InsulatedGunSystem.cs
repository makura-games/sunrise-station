using Content.Shared.Electrocution;
using Content.Shared.Inventory;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared._Sunrise.Electrocution;

public sealed partial class InsulatedGunSystem : EntitySystem
{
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
        var blocked = new TriggerGuardShotBlockedEvent(args.Args.User, args.Args.Used.Comp.UseKey);
        RaiseLocalEvent(ref blocked);
    }
}

[ByRefEvent]
public readonly record struct TriggerGuardShotBlockedEvent(EntityUid User, bool PrimaryFire);
