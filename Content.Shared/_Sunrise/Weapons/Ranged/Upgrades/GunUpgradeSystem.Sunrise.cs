using Content.Shared.DoAfter;
using Content.Shared._Sunrise.FiringPins;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Upgrades.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Ranged.Upgrades;

public sealed partial class GunUpgradeSystem
{
    // Sunrise added start - извлекаем установленный модификатор с задержкой отвёртки.
    private void OnInteractUsing(Entity<UpgradeableGunComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<FiringPinHolderComponent>(ent, out var holder)
            && _tool.HasQuality(args.Used, holder.PinExtractionMethod)
            && GetCurrentUpgrades(ent).Count == 0)
            return;

        args.Handled = TryDo(ent, args.Used, args.User);
    }

    public bool TryDo(Entity<UpgradeableGunComponent> ent, EntityUid tool, EntityUid user)
    {
        if (!CanDo(ent, tool, user))
            return false;

        return _tool.UseTool(tool,
            user,
            ent,
            ent.Comp.RemovalTime,
            ent.Comp.RemovalToolQuality,
            new GunUpgradeRemovalDoAfterEvent());
    }

    public bool CanDo(Entity<UpgradeableGunComponent> ent, EntityUid tool, EntityUid user, bool quiet = false)
    {
        if (!_tool.HasQuality(tool, ent.Comp.RemovalToolQuality))
            return false;

        if (GetCurrentUpgrades(ent).Count > 0)
            return true;

        if (!quiet)
            _popup.PopupEntity(Loc.GetString("upgradeable-gun-popup-no-upgrades"), ent, user);

        return false;
    }

    private void OnUpgradeRemovalDoAfter(Entity<UpgradeableGunComponent> ent, ref GunUpgradeRemovalDoAfterEvent args)
    {
        if (args.Cancelled || args.Used is not { } tool || !CanDo(ent, tool, args.User, quiet: true))
            return;

        Do(ent, args.User);
    }

    public void Do(Entity<UpgradeableGunComponent> ent, EntityUid user)
    {
        var container = _container.GetContainer(ent, ent.Comp.UpgradesContainerId);
        if (container.ContainedEntities.Count == 0)
            return;

        var upgrade = container.ContainedEntities[0];
        if (!_container.Remove(upgrade, container, destination: Transform(user).Coordinates))
            return;

        _hands.PickupOrDrop(user, upgrade, dropNear: true);
        _audio.PlayPredicted(ent.Comp.InsertSound, ent, user);
        _popup.PopupEntity(Loc.GetString("gun-upgrade-popup-remove", ("upgrade", upgrade), ("gun", ent.Owner)), user, user);
        _gun.RefreshModifiers(ent.Owner);

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(user):player} removed gun upgrade {ToPrettyString(upgrade)} from {ToPrettyString(ent.Owner)}.");
    }
    // Sunrise added end

    // Sunrise added start - сначала применяем прибавки всех модификаторов, затем их коэффициенты.
    private void OnGunShot(Entity<UpgradeableGunComponent> ent, ref AmmoShotEvent args)
    {
        var upgrades = GetCurrentUpgrades(ent);

        foreach (var ammo in args.FiredProjectiles)
        {
            if (!TryComp<ProjectileComponent>(ammo, out var proj))
                continue;

            foreach (var upgrade in upgrades)
            {
                if (TryComp<GunUpgradeDamageComponent>(upgrade, out var damageUpgrade))
                    proj.Damage += damageUpgrade.Damage;
            }

            foreach (var upgrade in upgrades)
            {
                if (!TryComp<GunUpgradeDamageComponent>(upgrade, out var damageUpgrade))
                    continue;

                foreach (var (type, multiplier) in damageUpgrade.DamageMultiplier.DamageDict)
                {
                    if (proj.Damage.DamageDict.TryGetValue(type, out var damage))
                        proj.Damage.DamageDict[type] = damage * multiplier;
                }
            }
        }
    }
    // Sunrise added end
}
