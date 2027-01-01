using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Turrets;

/// <summary>Проверяет цели по общему профилю контроля, без знания антагонистов.</summary>
public sealed partial class SharedTurretControlSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<DamageableComponent> _damageableQuery = default!;

    /// <summary>Проверяет, что цель не мертва, уязвима и проходит фильтры активного профиля.</summary>
    public bool IsValidTarget(Entity<TurretControlComponent> turret, EntityUid target)
    {
        var profile = _prototypes.Index(turret.Comp.Profile);
        return target != turret.Owner &&
               _mobStateQuery.TryComp(target, out var mobState) &&
               !_mobState.IsDead(target, mobState) &&
               _damageableQuery.HasComp(target) &&
               _whitelist.CheckBoth(target, profile.TargetBlacklist, profile.TargetWhitelist);
    }
}
