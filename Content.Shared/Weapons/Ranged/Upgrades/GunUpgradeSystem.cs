using System.Linq;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Tag;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Weapons.Ranged.Upgrades.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared.Weapons.Ranged.Upgrades;

public sealed partial class GunUpgradeSystem : EntitySystem
{
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private EntityWhitelistSystem _entityWhitelist = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        SubscribeLocalEvent<UpgradeableGunComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<UpgradeableGunComponent, AfterInteractUsingEvent>(OnAfterInteractUsing);
        // Sunrise added - отвёрткой снимаем модификаторы из контейнера ПКА.
        SubscribeLocalEvent<UpgradeableGunComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<UpgradeableGunComponent, GunUpgradeRemovalDoAfterEvent>(OnUpgradeRemovalDoAfter);
        SubscribeLocalEvent<UpgradeableGunComponent, ExaminedEvent>(OnExamine);

        SubscribeLocalEvent<UpgradeableGunComponent, GunRefreshModifiersEvent>(RelayEvent);
        // Sunrise added - упорядоченно применяем прибавки урона и коэффициенты ко всем дробинам выстрела.
        SubscribeLocalEvent<UpgradeableGunComponent, GunShotEvent>(OnGunShot);

        SubscribeLocalEvent<GunUpgradeFireRateComponent, GunRefreshModifiersEvent>(OnFireRateRefresh);
        SubscribeLocalEvent<GunUpgradeSpeedComponent, GunRefreshModifiersEvent>(OnSpeedRefresh);
    }

    private void RelayEvent<T>(Entity<UpgradeableGunComponent> ent, ref T args) where T : notnull
    {
        foreach (var upgrade in GetCurrentUpgrades(ent))
        {
            RaiseLocalEvent(upgrade, ref args);
        }
    }

    private void OnExamine(Entity<UpgradeableGunComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(UpgradeableGunComponent)))
        {
            foreach (var upgrade in GetCurrentUpgrades(ent))
            {
                args.PushMarkup(Loc.GetString(upgrade.Comp.ExamineText));
            }
        }
    }

    private void OnInit(Entity<UpgradeableGunComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, ent.Comp.UpgradesContainerId);
    }

    private void OnAfterInteractUsing(Entity<UpgradeableGunComponent> ent, ref AfterInteractUsingEvent args)
    {
        if (args.Handled || !args.CanReach || !TryComp<GunUpgradeComponent>(args.Used, out var upgradeComponent))
            return;

        if (GetCurrentUpgrades(ent).Count >= ent.Comp.MaxUpgradeCount)
        {
            _popup.PopupEntity(Loc.GetString("upgradeable-gun-popup-upgrade-limit"), ent, args.User);
            return;
        }

        if (_entityWhitelist.IsWhitelistFail(ent.Comp.Whitelist, args.Used))
            return;

        // Sunrise edit start - разрешаем повтор категорий только у настроенных протокинетов.
        if (!ent.Comp.AllowDuplicateUpgrades)
        {
            var currentUpgradeTags = GetCurrentUpgradeTags(ent).ToHashSet();
            if (upgradeComponent.Tags.Any(currentUpgradeTags.Contains))
            {
                _popup.PopupEntity(Loc.GetString("upgradeable-gun-popup-already-present"), ent, args.User);
                return;
            }
        }
        // Sunrise edit end

        args.Handled = _container.Insert(args.Used, _container.GetContainer(ent, ent.Comp.UpgradesContainerId));
        _audio.PlayPredicted(ent.Comp.InsertSound, ent, args.User);
        _popup.PopupEntity(Loc.GetString("gun-upgrade-popup-insert", ("upgrade", args.Used),("gun", ent.Owner)), args.User, args.User);
        _gun.RefreshModifiers(ent.Owner);

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(args.User):player} inserted gun upgrade {ToPrettyString(args.Used)} into {ToPrettyString(ent.Owner)}.");
    }

    // Sunrise added start - извлекаем установленный модификатор с задержкой отвёртки.
    private void OnInteractUsing(Entity<UpgradeableGunComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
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

    private void OnFireRateRefresh(Entity<GunUpgradeFireRateComponent> ent, ref GunRefreshModifiersEvent args)
    {
        args.FireRate *= ent.Comp.Coefficient;
    }

    private void OnSpeedRefresh(Entity<GunUpgradeSpeedComponent> ent, ref GunRefreshModifiersEvent args)
    {
        args.ProjectileSpeed *= ent.Comp.Coefficient;
    }

    // Sunrise added start - сначала применяем прибавки всех модификаторов, затем их коэффициенты.
    private void OnGunShot(Entity<UpgradeableGunComponent> ent, ref GunShotEvent args)
    {
        var upgrades = GetCurrentUpgrades(ent);

        foreach (var upgrade in upgrades)
            RaiseLocalEvent(upgrade, ref args);

        foreach (var (ammo, _) in args.Ammo)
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

    /// <summary>
    /// Gets the entities inside the gun's upgrade container.
    /// </summary>
    public HashSet<Entity<GunUpgradeComponent>> GetCurrentUpgrades(Entity<UpgradeableGunComponent> ent)
    {
        if (!_container.TryGetContainer(ent, ent.Comp.UpgradesContainerId, out var container))
            return new HashSet<Entity<GunUpgradeComponent>>();

        var upgrades = new HashSet<Entity<GunUpgradeComponent>>();
        foreach (var contained in container.ContainedEntities)
        {
            if (TryComp<GunUpgradeComponent>(contained, out var upgradeComp))
                upgrades.Add((contained, upgradeComp));
        }

        return upgrades;
    }

    /// <summary>
    /// Gets the tags of the upgrades currently applied.
    /// </summary>
    public IEnumerable<ProtoId<TagPrototype>> GetCurrentUpgradeTags(Entity<UpgradeableGunComponent> ent)
    {
        foreach (var upgrade in GetCurrentUpgrades(ent))
        {
            foreach (var tag in upgrade.Comp.Tags)
            {
                yield return tag;
            }
        }
    }
}
