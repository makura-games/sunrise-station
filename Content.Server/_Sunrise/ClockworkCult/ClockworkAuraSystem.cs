using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Bible.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.ClockworkCult;

/// <summary>
/// Локальная выборка для аур культа с общей проверкой жизненного цикла целей.
/// Буфер принадлежит вызывающей системе: вложенный эффект не портит текущий обход.
/// </summary>
public sealed partial class ClockworkAuraSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedEmpSystem _emp = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;

    private const int MaximumEmpVisitedEntities = 128;

    private readonly List<EntityUid> _invalidTargets = new();

    /// <summary>
    /// Заполняет переданный буфер доступными сущностями в точном радиусе на той же карте.
    /// </summary>
    public void CollectTargets(EntityCoordinates center, float radius, HashSet<EntityUid> targets)
    {
        targets.Clear();
        _lookup.GetEntitiesInRange(center, radius, targets);
        _invalidTargets.Clear();
        foreach (var target in targets)
        {
            if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
                !_xformQuery.TryGetComponent(target, out var xform) || !_transform.InRange(center, xform.Coordinates, radius))
            {
                _invalidTargets.Add(target);
            }
        }
        foreach (var target in _invalidTargets)
            targets.Remove(target);
    }

    public bool IsLivingCultist(EntityUid target)
    {
        return _cultistQuery.HasComponent(target) &&
            (!_mobStateQuery.TryGetComponent(target, out var state) || _mobState.IsAlive(target, state));
    }

    /// <summary>
    /// Применяет ЭМИ к жертве и вложенной экипировке, сохраняя электронику комнаты и защищённых мобов.
    /// </summary>
    public void ApplyEmpToMobAndEquipment(EntityUid target, float energy, TimeSpan duration, EntityUid source)
    {
        var queue = new Queue<EntityUid>();
        var items = new List<EntityUid>();
        queue.Enqueue(target);
        var visited = 0;
        while (queue.TryDequeue(out var uid) && visited++ < MaximumEmpVisitedEntities)
        {
            if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) ||
                _cultistQuery.HasComponent(uid) || HasComp<BibleUserComponent>(uid))
                continue;
            _emp.TryEmpEffects(uid, energy, duration, source);
            if (!TryComp<ContainerManagerComponent>(uid, out var manager))
                continue;
            items.Clear();
            foreach (var container in manager.Containers.Values)
                items.AddRange(container.ContainedEntities);
            foreach (var item in items)
                queue.Enqueue(item);
        }
    }

    /// <summary>Лечит только заданные типы урона, ограничивая каждый текущим положительным уроном.</summary>
    public void HealDamage(EntityUid target, DamageSpecifier amount)
    {
        if (!TryComp<DamageableComponent>(target, out var damageable))
            return;
        var damage = _damage.GetPositiveDamage((target, damageable));
        var healing = new DamageSpecifier();
        foreach (var (type, requested) in amount.DamageDict)
        {
            var take = FixedPoint2.Min(requested, damage.DamageDict.GetValueOrDefault(type));
            if (take > FixedPoint2.Zero)
                healing.DamageDict[type] = -take;
        }
        if (!healing.Empty)
            _damage.TryChangeDamage(target, healing, ignoreResistances: true, interruptsDoAfters: false, ignoreVariance: true);
    }

    /// <summary>
    /// Распределяет лечение по физическим и термическим типам, не превышая общий бюджет группы.
    /// </summary>
    public void HealDamage(EntityUid target, float brute, float burn, bool allTypes = false)
    {
        if (!TryComp<DamageableComponent>(target, out var damageable))
            return;
        var damage = _damage.GetPositiveDamage((target, damageable));
        var healing = new DamageSpecifier();
        if (allTypes)
        {
            foreach (var (type, current) in damage.DamageDict)
            {
                var amount = Math.Min(brute, current.Float());
                if (amount <= 0)
                    continue;
                healing.DamageDict[type] = -amount;
                brute -= amount;
            }
            _damage.TryChangeDamage(target, healing, ignoreResistances: true, interruptsDoAfters: false, ignoreVariance: true);
            return;
        }
        HealGroup(ClockworkDamageTypes.Brute, brute);
        HealGroup(ClockworkDamageTypes.AuraBurn, burn);
        _damage.TryChangeDamage(target, healing, ignoreResistances: true, interruptsDoAfters: false, ignoreVariance: true);

        void HealGroup(IReadOnlyList<ProtoId<DamageTypePrototype>> types, float budget)
        {
            foreach (var type in types)
            {
                var amount = Math.Min(budget, damage.DamageDict.GetValueOrDefault(type).Float());
                if (amount <= 0)
                    continue;
                healing.DamageDict[type] = -amount;
                budget -= amount;
            }
        }
    }
}
