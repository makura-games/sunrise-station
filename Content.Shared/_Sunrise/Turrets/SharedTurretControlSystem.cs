using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Turrets;

/// <summary>Проверяет цели по общему профилю контроля, без знания антагонистов.</summary>
public sealed partial class SharedTurretControlSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    /// <summary>Проверяет уязвимость цели и фильтры активного профиля.</summary>
    public bool IsValidTarget(Entity<TurretControlComponent> turret, EntityUid target)
    {
        var profile = _prototypes.Index(turret.Comp.Profile);
        return target != turret.Owner && HasComp<MobStateComponent>(target) && HasComp<DamageableComponent>(target) &&
            _whitelist.CheckBoth(target, profile.TargetBlacklist, profile.TargetWhitelist);
    }
}
