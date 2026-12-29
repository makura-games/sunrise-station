using System.Numerics;
using Content.Shared.Damage;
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

public readonly record struct CombatParticipant(MapCoordinates Position, Vector2 Velocity, bool Down)
{
    public float Speed => Velocity.Length();
}

public readonly record struct CombatSnapshot(CombatParticipant User, CombatParticipant? Target, SunriseGrabStage? Stage);

/// <summary>Параметры броска в боевом приёме.</summary>
public readonly record struct SunriseCombatThrowSettings(
    float MaxDistance,
    float Speed,
    bool RequireGrab = true,
    bool ScaleByMass = false);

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
    DamageSpecifier Damage);

public sealed partial class SharedCombatActionSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    private long _nextId;

    internal long NextId() => ++_nextId;

    internal CombatSnapshot Capture(EntityUid user, EntityUid? target)
    {
        var stage = TryComp<PullerComponent>(user, out var puller) && puller.Pulling == target
            && TryComp<SunriseGrabbedComponent>(target, out var grab) ? grab.Stage : (SunriseGrabStage?) null;
        return new(Sample(user), target is { } uid && !Deleted(uid) ? Sample(uid) : null, stage);
    }

    private CombatParticipant Sample(EntityUid uid)
        => new(_transform.GetMapCoordinates(uid), _physics.GetMapLinearVelocity(uid), _standing.IsDown(uid));

    internal void ResolveAction(SunriseCombatResolvedEvent result)
    {
        if (!_net.IsServer || TerminatingOrDeleted(result.User))
            return;

        if (result.Snapshot == null)
            result = result with { Snapshot = Capture(result.User, result.Target) };

        RaiseLocalEvent(result.User, ref result);
    }
}
