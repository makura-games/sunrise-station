using System.Numerics;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Tag;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Kind = Content.Shared._Sunrise.Combat.MartialArts.Conditions.MartialConditionKind;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

/// <summary>Проверяет условия приёмов и пассивных способностей без изменения участников.</summary>
public sealed partial class MartialEvaluationSystem : EntitySystem
{
    [Dependency] private SharedCombatActionSystem _actions = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private StatusEffectsSystem _statuses = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>Проверяет все условия списка. Пустой список не ограничивает выполнение.</summary>
    public bool Matches(MartialCondition[] conditions, in MartialActionContext input)
    {
        foreach (var condition in conditions)
        {
            if (Evaluate(condition, input) != true)
                return false;
        }
        return true;
    }

    /// <summary>Возвращает счётчик персонажа или пары участников.</summary>
    public float GetCounter(EntityUid owner, string name, EntityUid? partner = null)
    {
        if (!TryComp<MartialRuntimeComponent>(owner, out var runtime))
            return 0;
        return partner is { } target
            ? runtime.PairCounters.GetValueOrDefault(new(name, target))
            : runtime.Counters.GetValueOrDefault(name);
    }

    /// <summary>Заменяет значение счётчика персонажа или пары участников.</summary>
    public void SetCounter(EntityUid owner, string name, float value, EntityUid? partner = null)
    {
        if (!float.IsFinite(value))
            return;
        var runtime = EnsureComp<MartialRuntimeComponent>(owner);
        if (partner is { } target)
            runtime.PairCounters[new(name, target)] = value;
        else
            runtime.Counters[name] = value;
    }

    /// <summary>Изменяет значение счётчика персонажа или пары участников.</summary>
    public void AddCounter(EntityUid owner, string name, float amount, EntityUid? partner = null)
        => SetCounter(owner, name, GetCounter(owner, name, partner) + amount, partner);

    /// <summary>Удаляет счётчик персонажа или пары участников.</summary>
    public void ResetCounter(EntityUid owner, string name, EntityUid? partner = null)
    {
        if (!TryComp<MartialRuntimeComponent>(owner, out var runtime))
            return;
        if (partner is { } target)
            runtime.PairCounters.Remove(new(name, target));
        else
            runtime.Counters.Remove(name);
    }

    // Отсутствие участника или данных снимка нельзя превратить в успех инверсией.
    private bool? Evaluate(MartialCondition condition, in MartialActionContext input)
    {
        var result = condition.Kind switch
        {
            Kind.All or Kind.Any => Group(condition, input),
            Kind.Not => !Evaluate(condition.Conditions[0], input),
            _ => CheckSubject(condition, input),
        };
        return condition.Invert ? !result : result;
    }

    private bool? Group(MartialCondition condition, in MartialActionContext input)
    {
        var any = condition.Kind == Kind.Any;
        bool? result = !any;
        foreach (var child in condition.Conditions)
        {
            var met = Evaluate(child, input);
            if (met == any)
                return any;
            if (met == null)
                result = null;
        }
        return result;
    }

    // При входящей атаке оружие остаётся исходным, а безоружный атакующий теперь является целью.
    internal static EntityUid? Subject(MartialSubject subject, in MartialActionContext input)
        => subject switch
        {
            MartialSubject.User => input.User,
            MartialSubject.Target => input.Target,
            MartialSubject.Weapon when input.Source != input.User && input.Source != input.Target => input.Source,
            _ => null,
        };

    private bool? CheckSubject(MartialCondition c, in MartialActionContext input)
    {
        var subject = c.EffectiveSubject;
        if (Subject(subject, input) is not { } uid || TerminatingOrDeleted(uid))
            return null;

        var user = subject == MartialSubject.User;
        var other = user ? input.Target : input.User;
        if (other is { } partner && TerminatingOrDeleted(partner))
            other = null;

        CombatParticipant? state = null;
        if (c.Sample == MartialSample.Snapshot)
        {
            state = user ? input.UserState : input.TargetState;
            if (state == null || subject == MartialSubject.Weapon)
                return null;
        }

        return c.Kind switch
        {
            Kind.DealtDamage => input.DealtDamage,
            Kind.Standing => !(state?.Down ?? _standing.IsDown(uid)),
            Kind.Down => state?.Down ?? _standing.IsDown(uid),
            Kind.Alive => state?.Alive ?? _mobs.IsAlive(uid),
            Kind.Dead => state?.Dead ?? _mobs.IsDead(uid),
            Kind.Critical => state?.Critical ?? _mobs.IsCritical(uid),
            Kind.Unarmed => state?.Unarmed ?? _actions.IsUnarmed(uid),
            Kind.DifferentEntities => other is { } different ? uid != different : null,
            Kind.Stamina => TryComp<StaminaComponent>(uid, out var stamina)
                && Within(c, MathF.Max(0, stamina.CritThreshold - _stamina.GetStaminaDamage(uid, stamina))),
            Kind.FreeHands => Within(c, _hands.CountFreeHands(uid)),
            Kind.Weapon or Kind.Equipped => CheckEquipment(c, uid),
            Kind.Holding or Kind.GrabStage => CheckGrab(c, uid, other, state),
            Kind.Speed => Within(c, state?.Speed ?? _physics.GetMapLinearVelocity(uid).Length()),
            Kind.Direction or Kind.Distance => CheckPosition(c, uid, other, state, input),
            Kind.Tag => _tags.HasTag(uid, c.Tag!.Value),
            Kind.Status => Remaining(uid, c.Status!.Value) is { } time && Within(c, time),
            Kind.Counter => Counter(uid, c.Counter!, c.Scope, input) is { } count ? Within(c, count) : null,
            Kind.Territory => InTerritory(uid, c.Tag!.Value, c.Radius!.Value),
            _ => null,
        };
    }

    private static bool Within(MartialCondition c, float value)
        => !(value < c.Min || value > c.Max);

    private bool CheckEquipment(MartialCondition c, EntityUid uid)
    {
        if (c.Kind == Kind.Equipped)
            return _inventory.TryGetSlotEntity(uid, c.Slot!, out var worn)
                && (c.Tag is not { } tag || _tags.HasTag(worn.Value, tag));

        if (c.Subject == MartialSubject.Weapon)
            return IsWeapon(uid, c.Tag);

        foreach (var item in _hands.EnumerateHeld(uid))
        {
            if (IsWeapon(item, c.Tag))
                return true;
        }
        return false;
    }

    private bool? CheckGrab(MartialCondition c, EntityUid uid, EntityUid? other, CombatParticipant? state)
    {
        if (other is not { } held)
            return null;
        if ((state is { } saved ? saved.HeldTarget : _actions.HeldTarget(uid)) != held)
            return false;
        if (c.Kind == Kind.Holding)
            return true;

        var stage = state is { } snapshot ? snapshot.HeldStage : Comp<SunriseGrabbedComponent>(held).Stage;
        return stage != null && !(stage < c.MinStage || stage > c.MaxStage);
    }

    private bool? CheckPosition(MartialCondition c, EntityUid uid, EntityUid? other,
        CombatParticipant? state, in MartialActionContext input)
    {
        if (other is not { } second)
            return null;
        var origin = state?.Position ?? _transform.GetMapCoordinates(uid);
        var destination = state != null
            ? (c.EffectiveSubject == MartialSubject.User ? input.TargetState : input.UserState)?.Position
            : _transform.GetMapCoordinates(second);
        if (destination == null || destination.Value.MapId != origin.MapId)
            return null;

        var delta = destination.Value.Position - origin.Position;
        if (c.Kind == Kind.Distance)
            return Within(c, delta.Length());

        var facing = state?.Facing ?? _transform.GetWorldRotation(uid).ToWorldVec();
        if (delta == Vector2.Zero || facing == Vector2.Zero)
            return null;
        var dot = Vector2.Dot(facing, Vector2.Normalize(delta));
        return Within(c, MathF.Acos(Math.Clamp(dot, -1, 1)) * (180 / MathF.PI));
    }

    private bool InTerritory(EntityUid uid, ProtoId<TagPrototype> tag, float radius)
    {
        foreach (var marker in _lookup.GetEntitiesInRange<TagComponent>(Transform(uid).Coordinates,
                     radius, LookupFlags.Uncontained))
        {
            if (_tags.HasTag(marker.Comp, tag))
                return true;
        }
        return false;
    }

    private bool IsWeapon(EntityUid item, ProtoId<TagPrototype>? tag)
        => (HasComp<MeleeWeaponComponent>(item) || HasComp<GunComponent>(item))
            && (tag == null || _tags.HasTag(item, tag.Value));

    private float? Counter(EntityUid owner, string name, MartialScope? scope, in MartialActionContext input)
    {
        if (scope != MartialScope.Pair)
            return GetCounter(owner, name);

        if (input.Target is not { } target || target == input.User || TerminatingOrDeleted(target)
            || TerminatingOrDeleted(input.User))
            return null;

        return GetCounter(owner, name, owner == input.User ? target : input.User);
    }

    private float? Remaining(EntityUid uid, EntProtoId status)
    {
        if (!TryComp<StatusEffectContainerComponent>(uid, out var container)
            || !_statuses.TryGetTime(uid, status, out var time, container)
            || time.StartEffectTime > _timing.CurTime || time.EndEffectTime is { } end && end <= _timing.CurTime)
            return null;
        return time.EndEffectTime is { } endTime ? (float) (endTime - _timing.CurTime).TotalSeconds : float.MaxValue;
    }
}
