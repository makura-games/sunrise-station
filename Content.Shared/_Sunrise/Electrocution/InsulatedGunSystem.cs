using Content.Shared._Sunrise.Weapons.Ranged;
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
        SubscribeLocalEvent<ThickFingersComponent, ShotAttemptedEvent>(OnThickFingersShootAttempted);
    }

    private void OnShootAttempted(
        Entity<InsulatedComponent> ent,
        ref InventoryRelayedEvent<ShotAttemptedEvent> args)
    {
        if (ent.Comp.PreventOperatingGuns)
            BlockStandardTrigger(ref args.Args, ref ent.Comp.NextGunPopup);
    }

    private void OnThickFingersShootAttempted(Entity<ThickFingersComponent> ent, ref ShotAttemptedEvent args)
    {
        if (ent.Owner == args.User)
            BlockStandardTrigger(ref args, ref ent.Comp.NextGunPopup);
    }

    private void BlockStandardTrigger(ref ShotAttemptedEvent args, ref TimeSpan nextPopup)
    {
        if (args.Cancelled || args.Used.Comp.BigTrigger)
            return;

        args.Cancel();
        if (!_timing.IsFirstTimePredicted || _timing.CurTime < nextPopup)
            return;

        nextPopup = _timing.CurTime + PopupCooldown;
        _popup.PopupEntity(Loc.GetString("gun-trigger-guard-too-small"), args.User, args.User);
    }
}
