using Content.Shared.Actions.Components;
using Content.Shared.Anomaly.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Damage.Components;
using Content.Shared.DoAfter;
using Content.Shared.Metabolism;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.StatusEffect;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Shared._Sunrise.TimeDilation;

public sealed partial class SharedTimeDilationSystem
{
    [Dependency] private SharedContainerSystem _processContainers = default!;
    [Dependency] private EntityQuery<ActorComponent> _processActorQuery = default!;
    [Dependency] private EntityQuery<AnomalyComponent> _anomalyQuery = default!;
    [Dependency] private EntityQuery<BodyComponent> _bodyQuery = default!;
    [Dependency] private EntityQuery<MetabolizerComponent> _metabolizerQuery = default!;
    [Dependency] private EntityQuery<OrganComponent> _organQuery = default!;
    [Dependency] private EntityQuery<MovementSpeedModifierComponent> _processMovementQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _processMobQuery = default!;
    [Dependency] private EntityQuery<DoAfterComponent> _processDoAfterQuery = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _processBloodQuery = default!;
    [Dependency] private EntityQuery<StaminaComponent> _processStaminaQuery = default!;
    [Dependency] private EntityQuery<PassiveDamageComponent> _processDamageQuery = default!;
    [Dependency] private EntityQuery<SatiationComponent> _processSatiationQuery = default!;
    [Dependency] private EntityQuery<SatiationDamageComponent> _processSatiationDamageQuery = default!;
    [Dependency] private EntityQuery<FlammableComponent> _processFireQuery = default!;
    [Dependency] private EntityQuery<ActiveStatusEffectsComponent> _processLegacyStatusQuery = default!;
    [Dependency] private EntityQuery<StatusEffectContainerComponent> _processStatusQuery = default!;
    [Dependency] private EntityQuery<ActionsComponent> _processActionsQuery = default!;
    [Dependency] private EntityQuery<GunComponent> _processGunQuery = default!;
    [Dependency] private EntityQuery<RechargeBasicEntityAmmoComponent> _processRechargeQuery = default!;
    [Dependency] private EntityQuery<BallisticAmmoSelfRefillerComponent> _processRefillQuery = default!;
    [Dependency] private EntityQuery<BatteryAmmoProviderComponent> _processBatteryAmmoQuery = default!;

    private bool CanDilateProcess(EntityUid uid, TimeDilationFieldImmunity? immunity)
    {
        var equipment = _processGunQuery.HasComp(uid) || _processRechargeQuery.HasComp(uid) ||
            _processRefillQuery.HasComp(uid) || _processBatteryAmmoQuery.HasComp(uid);
        if ((!equipment && !HasPersonalProcess(uid)) || IsFieldImmune(uid, immunity))
            return false;

        if (!equipment || immunity == null)
            return true;

        // Переносимое оружие учитывает иммунитет ближайшего владельца в цепочке контейнеров.
        while (_processContainers.TryGetContainingContainer((uid, null, null), out var container))
        {
            uid = container.Owner;
            if (_bodyQuery.HasComp(uid) || _processMobQuery.HasComp(uid) || _processActorQuery.HasComp(uid))
                return !IsFieldImmune(uid, immunity);
        }

        return true;
    }

    private bool HasPersonalProcess(EntityUid uid) =>
        _anomalyQuery.HasComp(uid) || _bodyQuery.HasComp(uid) || _processActorQuery.HasComp(uid) ||
        _processMovementQuery.HasComp(uid) || _processMobQuery.HasComp(uid) || _processDoAfterQuery.HasComp(uid) ||
        _processBloodQuery.HasComp(uid) || _processStaminaQuery.HasComp(uid) || _processDamageQuery.HasComp(uid) ||
        _processSatiationQuery.HasComp(uid) || _processSatiationDamageQuery.HasComp(uid) ||
        _processLegacyStatusQuery.HasComp(uid) || _processStatusQuery.HasComp(uid) || _processActionsQuery.HasComp(uid) ||
        _processFireQuery.TryComp(uid, out var fire) && (fire.OnFire || fire.FireStacks != 0f) ||
        // Установленные органы используют вклад тела, включая его иммунитет к полю.
        _metabolizerQuery.HasComp(uid) && (!_organQuery.TryComp(uid, out var organ) || organ.Body == null);
}
