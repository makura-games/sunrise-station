using Content.Shared.Damage;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.TileAttacks;

/// <summary>
/// Атака по тайлам с предупреждением. Форма делит тайлы на шаги: тайлы шага вместе показывают
/// предупреждение и через <see cref="Windup"/> вместе бьют всех, чей центр стоит на них.
/// </summary>
[Prototype]
public sealed partial class TileAttackPrototype : IPrototype, IInheritingPrototype
{
    /// <inheritdoc/>
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<TileAttackPrototype>))]
    public string[]? Parents { get; private set; }

    /// <inheritdoc/>
    [NeverPushInheritance, AbstractDataField]
    public bool Abstract { get; private set; }

    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Какие тайлы бьются и в каком порядке.
    /// </summary>
    [DataField(required: true)]
    public TileAttackShape Shape = default!;

    /// <summary>
    /// Сколько метка <see cref="CentreEffect"/> видна до первого шага.
    /// </summary>
    [DataField]
    public TimeSpan Delay;

    /// <summary>
    /// Время от предупреждения на тайле до удара по нему.
    /// </summary>
    [DataField]
    public TimeSpan Windup = TimeSpan.FromSeconds(0.9);

    /// <summary>
    /// Сколько после удара тайл ещё бьёт тех, кто на него шагнул.
    /// </summary>
    [DataField]
    public TimeSpan ImpactWindow = TimeSpan.FromSeconds(0.15);

    /// <summary>
    /// Время между соседними шагами.
    /// </summary>
    [DataField]
    public TimeSpan StepDelay;

    /// <summary>
    /// Добавка к <see cref="StepDelay"/> за каждый оставшийся шаг: внутренние кольца идут медленнее внешних.
    /// </summary>
    [DataField]
    public TimeSpan StepDelayRemaining;

    /// <summary>
    /// Урон одного попадания.
    /// </summary>
    [DataField]
    public DamageSpecifier Damage = new();

    /// <summary>
    /// Бронепробитие урона.
    /// </summary>
    [DataField]
    public float ArmorPenetration;

    /// <summary>
    /// Сколько уровней горения получает и сразу поджигает попадание.
    /// </summary>
    [DataField]
    public float FireStacks;

    /// <summary>
    /// На сколько попадание сбивает с ног.
    /// </summary>
    [DataField]
    public TimeSpan Knockdown;

    /// <summary>
    /// На сколько тайлов попадание отбрасывает от центра атаки.
    /// </summary>
    [DataField]
    public float ThrowDistance;

    /// <summary>
    /// Множитель урона и огня по тем, кто лежит в крите: их ещё должны успеть вытащить. Отброс на них не действует.
    /// </summary>
    [DataField]
    public float CriticalMultiplier = 0.25f;

    /// <summary>
    /// Одну жертву атака бьёт один раз. Иначе по разу за каждый шаг.
    /// </summary>
    [DataField]
    public bool OncePerAttack = true;

    /// <summary>
    /// В каком радиусе от центра удар трясёт камеру, 0 — не трясёт.
    /// </summary>
    [DataField]
    public float CameraKickRange;

    /// <summary>
    /// Метка в центре атаки, появляется сразу.
    /// </summary>
    [DataField]
    public EntProtoId? CentreEffect;

    /// <summary>
    /// Предупреждение на каждом тайле шага. Как и остальные эффекты, должно исчезать само.
    /// </summary>
    [DataField]
    public EntProtoId? TileEffect;

    /// <summary>
    /// Вспышка на каждом тайле в момент удара.
    /// </summary>
    [DataField]
    public EntProtoId? ImpactEffect;

    /// <summary>
    /// Что остаётся на каждом тайле после удара: горящая земля, выводок. В отличие от эффектов живёт на сервере.
    /// </summary>
    [DataField]
    public EntProtoId? Residue;

    /// <summary>
    /// Звук предупреждения, один на шаг.
    /// </summary>
    [DataField]
    public SoundSpecifier? WarningSound;

    /// <summary>
    /// Звук удара, один на шаг.
    /// </summary>
    [DataField]
    public SoundSpecifier? ImpactSound;

    /// <summary>
    /// Кого атака не бьёт. Самого атакующего она не бьёт никогда.
    /// </summary>
    [DataField]
    public EntityWhitelist? Blacklist;

    /// <summary>
    /// Что из закреплённого на тайле удар разрушает, например породу.
    /// </summary>
    [DataField]
    public EntityWhitelist? Destroys;
}
