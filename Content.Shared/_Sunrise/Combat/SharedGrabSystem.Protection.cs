using Content.Shared.Alert;
using Content.Shared.Hands;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat;

public sealed partial class SharedGrabSystem
{
    [Dependency] private ItemToggleSystem _itemToggle = default!;

    // Условия защиты общие для попытки захвата и значка на панели статусов.
    private static readonly ProtoId<AlertPrototype> GrabProtectionAlert = "SunriseMeleeHandsFull";

    private void InitializeProtection()
    {
        if (_net.IsClient)
            return;

        SubscribeLocalEvent<SunriseGrabProtectionComponent, MapInitEvent>(OnProtectionInit);
        SubscribeLocalEvent<SunriseGrabProtectionComponent, ItemToggledEvent>(OnProtectionToggled);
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

    private void OnProtectionToggled(Entity<SunriseGrabProtectionComponent> ent, ref ItemToggledEvent args)
    {
        if (_hands.IsHeld(ent.Owner, out var holder))
            UpdateProtectionAlert(holder.Value);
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

    private bool HasGrabProtection(EntityUid target)
    {
        TryComp<SunriseGrabProtectionComponent>(target, out var protection);
        if (protection?.PreventsGrab == true)
            return true;

        var weapons = 0;
        foreach (var item in _hands.EnumerateHeld(target))
        {
            TryComp<SunriseGrabProtectionComponent>(item, out var itemProtection);
            if (itemProtection?.PreventsGrab == true && _itemToggle.IsActivated(item))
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
