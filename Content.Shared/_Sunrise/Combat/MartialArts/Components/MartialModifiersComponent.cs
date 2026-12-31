using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Combat.MartialArts.Components;

/// <summary>Состояние всех модификаторов на носителе, включая наложенные другими бойцами.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class MartialModifiersComponent : Component
{
    /// <summary>Генератор копирует список при откате. Его элементы неизменяемы.</summary>
    [AutoNetworkedField] public List<ActiveMartialModifier> Entries = [];

    /// <summary>Первое истечение по игровому времени или null при отсутствии таймеров.</summary>
    [AutoNetworkedField, AutoPausedField] public TimeSpan? NextExpiry;

    /// <summary>Готовые коэффициенты для запросов движения и боя.</summary>
    [AutoNetworkedField] public MartialStats Stats = MartialStats.Neutral;
}

/// <summary>Ограничивает обход таймеров носителями со сроком истечения.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MartialModifierTimerComponent : Component;

[Serializable, NetSerializable]
public enum MartialAbilityKind : byte { Move, StatePassive, ReactivePassive }

/// <summary>Постоянный ключ способности без номера конкретного удара.</summary>
[Serializable, NetSerializable]
public readonly record struct MartialSourceKey(NetEntity User, MartialAbilityKind Kind, string Ability, string? SourceId = null);

[Serializable, NetSerializable]
public readonly record struct ActiveMartialModifier(ProtoId<MartialModifierPrototype> ModifierId,
    MartialSourceKey SourceKey, ProtoId<MartialArtPrototype> Style, TimeSpan? ExpiresAt, int Stacks, float Amount);

[Serializable, NetSerializable]
public readonly record struct MartialStats(float AttackRate, float Damage, float MovementSpeed,
    float ExtraDamage, float ExtraAttackRate, float IncomingDamage)
{
    public static readonly MartialStats Neutral = new(1, 1, 1, 0, 0, 1);
}
