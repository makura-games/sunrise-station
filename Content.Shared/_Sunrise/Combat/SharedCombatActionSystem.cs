using Content.Shared.Damage;
using Robust.Shared.Network;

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
}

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
    bool Internal = false);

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

    private long _nextId;

    internal long NextId() => ++_nextId;

    internal void ResolveAction(SunriseCombatResolvedEvent result)
    {
        if (_net.IsServer && !TerminatingOrDeleted(result.User))
            RaiseLocalEvent(result.User, ref result);
    }
}
