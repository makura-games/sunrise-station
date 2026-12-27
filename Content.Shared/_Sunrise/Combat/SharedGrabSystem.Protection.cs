using Content.Shared.Alert;
using Content.Shared.Hands;
using Content.Shared.Mobs.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat;

public sealed partial class SharedGrabSystem
{
    // Условия защиты общие для попытки захвата и значка на панели статусов.
    private static readonly ProtoId<AlertPrototype> GrabProtectionAlert = "SunriseMeleeHandsFull";

    private void InitializeProtection()
    {
        if (_net.IsClient)
            return;

        SubscribeLocalEvent<SunriseGrabProtectionComponent, MapInitEvent>(OnProtectionInit);
        SubscribeLocalEvent<MobStateComponent, DidEquipHandEvent>(OnHandEquipped);
        SubscribeLocalEvent<MobStateComponent, DidUnequipHandEvent>(OnHandUnequipped);
        SubscribeLocalEvent<MobStateComponent, HandCountChangedEvent>(OnHandCountChanged);
        SubscribeLocalEvent<MeleeWeaponComponent, ItemWieldedEvent>(OnWielded);
        SubscribeLocalEvent<MeleeWeaponComponent, ItemUnwieldedEvent>(OnUnwielded);
    }

    private void OnProtectionInit(Entity<SunriseGrabProtectionComponent> ent, ref MapInitEvent args)
    {
        if (HasComp<MobStateComponent>(ent))
            UpdateProtectionAlert(ent);
    }

    private void OnHandEquipped(Entity<MobStateComponent> ent, ref DidEquipHandEvent args)
    {
        UpdateProtectionAlert(ent);
    }

    private void OnHandUnequipped(Entity<MobStateComponent> ent, ref DidUnequipHandEvent args)
    {
        UpdateProtectionAlert(ent);
    }

    private void OnHandCountChanged(Entity<MobStateComponent> ent, ref HandCountChangedEvent args)
    {
        UpdateProtectionAlert(ent);
    }

    private void OnWielded(Entity<MeleeWeaponComponent> ent, ref ItemWieldedEvent args)
    {
        UpdateProtectionAlert(args.User);
    }

    private void OnUnwielded(Entity<MeleeWeaponComponent> ent, ref ItemUnwieldedEvent args)
    {
        UpdateProtectionAlert(args.User);
    }

    private void UpdateProtectionAlert(EntityUid target)
    {
        if (TerminatingOrDeleted(target) || !HasComp<AlertsComponent>(target))
            return;

        if (HasGrabProtection(target))
            _alerts.ShowAlert(target, GrabProtectionAlert);
        else
            _alerts.ClearAlert(target, GrabProtectionAlert);
    }

    private bool IsProtectedFromGrab(EntityUid user, EntityUid target)
    {
        if (!HasGrabProtection(target))
            return false;

        // Персональный обход защиты атакующим не меняет статус цели для остальных.
        var bypass = new SunriseGrabProtectionBypassEvent(user, target);
        RaiseLocalEvent(user, ref bypass);
        return !bypass.CanBypass;
    }

    private bool HasGrabProtection(EntityUid target)
    {
        TryComp<SunriseGrabProtectionComponent>(target, out var protection);
        if (protection?.PreventsGrab == true)
            return true;

        var weapons = 0;
        foreach (var item in _hands.EnumerateHeld(target))
        {
            TryComp<SunriseGrabProtectionComponent>(item, out var itemProtection);
            if (itemProtection?.PreventsGrab == true)
                return true;

            if (protection == null || itemProtection?.CountsAsMeleeWeapon == false
                || !HasComp<MeleeWeaponComponent>(item) || HasComp<GunComponent>(item))
                continue;

            if (protection.PreventsGrabWhenWielded && TryComp<WieldableComponent>(item, out var wieldable)
                && wieldable.Wielded && wieldable.FreeHandsRequired > 0)
                return true;

            if (protection.MeleeWeaponsRequired > 0 && ++weapons >= protection.MeleeWeaponsRequired)
                return true;
        }

        return false;
    }
}
