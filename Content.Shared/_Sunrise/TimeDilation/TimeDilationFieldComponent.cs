using Content.Shared.NPC.Prototypes;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.TimeDilation;

/// <summary>Задаёт круглое поле замедления, его множители и иммунитеты целей.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class TimeDilationFieldComponent : Component
{
    [DataField(required: true)]
    public float Radius;

    [DataField]
    public float MovementSpeedMultiplier = 1f;

    [DataField]
    public float AttackRateMultiplier = 1f;

    [DataField]
    public float ProjectileSpeedMultiplier = 1f;

    /// <summary>Скорость позиционных звуков, исходящих из поля. Ноль ставит звук на паузу.</summary>
    [DataField]
    public float AudioSpeedMultiplier = 1f;

    /// <summary>Освобождает выбранные сущности от замедления движения и ближних атак.</summary>
    [DataField]
    public TimeDilationFieldImmunity? MovementImmunity;

    /// <summary>Освобождает выбранные сущности от замедления бросков, выстрелов и таймеров.</summary>
    [DataField]
    public TimeDilationFieldImmunity? ProjectileImmunity;

    /// <summary>Интервал поиска целей с модификатором передвижения.</summary>
    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(0.05);

    /// <summary>Время действия вклада после обновления. При выходе вклад снимается сразу после обнаружения.</summary>
    [DataField]
    public TimeSpan RefreshDuration = TimeSpan.FromSeconds(0.25);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    internal TimeSpan NextUpdate;

    internal Dictionary<EntityUid, TimeDilationModifiers> AffectedTargets = new();
    internal Dictionary<EntityUid, TimeDilationModifiers> CurrentTargets = new();
}

/// <summary>Иммунитет действует при совпадении списка сущностей или любой из указанных фракций.</summary>
[DataDefinition]
public sealed partial class TimeDilationFieldImmunity
{
    [DataField]
    public EntityWhitelist? Whitelist;

    [DataField]
    public HashSet<ProtoId<NpcFactionPrototype>> Factions = new();
}
