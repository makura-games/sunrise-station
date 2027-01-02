using System.Numerics;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Standing;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Systems;

namespace Content.Shared._Sunrise.Combat;

public enum SunriseCombatAction
{
    Grab,
    GrabRepeat,
    Disarm,
    UnarmedHit,
    WeaponHit,
    Miss,
    Finisher,
    SelfDisarm,
    Hug,
}

public readonly record struct CombatParticipant(MapCoordinates Position, Vector2 Velocity, bool Down,
    bool Alive = false, bool Unarmed = false, EntityUid? HeldTarget = null,
    bool Dead = false, bool Critical = false, Vector2 Facing = default, SunriseGrabStage? HeldStage = null,
    bool Exhausted = false)
{
    public float Speed => Velocity.Length();
}

public readonly record struct CombatSnapshot(CombatParticipant User, CombatParticipant? Target, SunriseGrabStage? Stage);

/// <summary>Параметры броска в боевом приёме.</summary>
public readonly record struct SunriseCombatThrowSettings(
    float MaxDistance,
    float Speed,
    bool RequireGrab = true,
    bool ScaleByMass = false,
    bool CheckGrabProtection = true);

/// <summary>Подтверждённое сервером действие. Взмах даёт один результат даже при нескольких попаданиях.</summary>
[ByRefEvent]
public readonly record struct SunriseCombatResolvedEvent(
    long ActionId,
    EntityUid User,
    EntityUid? Target,
    SunriseCombatAction Action,
    EntityUid? Weapon = null,
    bool Wide = false,
    SunriseGrabStage? PreviousStage = null,
    SunriseGrabStage? Stage = null,
    bool Internal = false,
    CombatSnapshot? Snapshot = null,
    bool DealtDamage = false);

/// <summary>Перед уроном обычного удара. У всех целей одного взмаха общий номер атаки.</summary>
[ByRefEvent]
public record struct SunriseBeforeMeleeDamageEvent(
    long ActionId,
    EntityUid User,
    EntityUid Target,
    EntityUid Weapon,
    bool Wide,
    DamageSpecifier Damage,
    bool Unarmed,
    CombatSnapshot? Snapshot = null,
    bool Primary = true);

/// <summary>Итог попадания по дополнительной цели взмаха для её защитных реакций.</summary>
[ByRefEvent]
public readonly record struct SunriseSecondaryHitEvent(long ActionId, EntityUid User, EntityUid Weapon,
    CombatSnapshot Snapshot, bool DealtDamage);

public sealed partial class SharedCombatActionSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    private long _nextId;

    /// <summary>Общий номер исходного действия или перехода движения без регистрации боевого шага.</summary>
    public long NextId() => ++_nextId;

    /// <summary>Сохраняет состояние участников до изменения мира.</summary>
    public CombatSnapshot Capture(EntityUid user, EntityUid? target)
    {
        var actor = Sample(user);
        var stage = actor.HeldTarget == target ? actor.HeldStage : null;
        return new(actor, target is { } uid && !Deleted(uid) ? Sample(uid) : null, stage);
    }

    /// <summary>Проверяет обе стороны захвата, исключая обычное перетаскивание.</summary>
    public EntityUid? HeldTarget(EntityUid uid)
        => TryComp<PullerComponent>(uid, out var puller) && puller.Pulling is { } target
            && HasComp<SunriseGrabbedComponent>(target) && TryComp<PullableComponent>(target, out var pulled)
            && pulled.Puller == uid ? target : null;

    /// <summary>Свободная рука и виртуальный предмет захвата допускают безоружный ввод.</summary>
    public bool IsUnarmed(EntityUid uid)
        => !_hands.TryGetActiveItem(uid, out var item) || HasComp<VirtualItemComponent>(item);

    private CombatParticipant Sample(EntityUid uid)
    {
        var held = HeldTarget(uid);
        return new(_transform.GetMapCoordinates(uid), _physics.GetMapLinearVelocity(uid), _standing.IsDown(uid),
            _mobs.IsAlive(uid), IsUnarmed(uid), held, _mobs.IsDead(uid), _mobs.IsCritical(uid),
            _transform.GetWorldRotation(uid).ToWorldVec(),
            held is { } target ? Comp<SunriseGrabbedComponent>(target).Stage : null,
            TryComp<StaminaComponent>(uid, out var stamina) && stamina.Critical);
    }

    internal void ResolveAction(SunriseCombatResolvedEvent result)
    {
        if (!_net.IsServer || TerminatingOrDeleted(result.User))
            return;

        if (result.Snapshot == null)
            result = result with { Snapshot = Capture(result.User, result.Target) };

        RaiseLocalEvent(result.User, ref result);
    }
}
