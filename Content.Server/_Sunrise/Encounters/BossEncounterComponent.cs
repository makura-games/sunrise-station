using Content.Shared._Sunrise.TileAttacks;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Босс с ареной вокруг своего места: спит, пока игроки не подойдут, и бросает бой, когда на арене никого не осталось.
/// Бьёт он силами HTN по цели из <c>CurrentOrderedTarget</c>, а приёмы задаёт <see cref="BossMovesComponent"/>.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(BossEncounterSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class BossEncounterComponent : Component
{
    /// <summary>
    /// Радиус арены. Босс не выходит за неё, а снаружи замечает только участников боя у самого края.
    /// </summary>
    [DataField]
    public float Radius = 11f;

    /// <summary>
    /// С какого расстояния игрок будит босса.
    /// </summary>
    [DataField]
    public float WakeRadius = 6f;

    /// <summary>
    /// Сколько игрок должен пробыть рядом, чтобы босс проснулся.
    /// </summary>
    [DataField]
    public TimeSpan WakeDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Сколько босс просыпается, прежде чем начать бой.
    /// </summary>
    [DataField]
    public TimeSpan WakeTime = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Звук пробуждения.
    /// </summary>
    [DataField]
    public SoundSpecifier? WakeSound;

    /// <summary>
    /// Безвредная атака вокруг босса, пока он просыпается.
    /// </summary>
    [DataField]
    public ProtoId<TileAttackPrototype>? WakeAttack;

    /// <summary>
    /// Сколько здоровья прибавляет каждый участник сверх первого. Опоздавший прибавляет только оставшуюся долю.
    /// </summary>
    [DataField]
    public float HealthPerExtra = 1400f;

    /// <summary>
    /// За скольких участников сверх первого здоровье ещё растёт.
    /// </summary>
    [DataField]
    public int MaxExtra = 5;

    /// <summary>
    /// Сколько игрок остаётся участником боя, после того как ушёл с арены или в последний раз ударил босса.
    /// </summary>
    [DataField]
    public TimeSpan ParticipantMemory = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Как часто босс меняет цель.
    /// </summary>
    [DataField]
    public TimeSpan TargetSwitchDelay = TimeSpan.FromSeconds(10);

    /// <summary>
    /// На сколько тайлов за край арены ещё можно отойти и при этом ранить босса.
    /// </summary>
    [DataField]
    public float OutsideMargin = 3f;

    /// <summary>
    /// Вспышка щита на боссе, когда урон не прошёл: обидчик слишком далеко или спрятался.
    /// </summary>
    [DataField]
    public EntProtoId? ShieldEffect;

    /// <summary>
    /// Через сколько босс уходит домой, если на арене нет живых игроков.
    /// </summary>
    [DataField]
    public TimeSpan ResetDelay = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Через сколько без живых игроков на арене босс полностью вылечится и уснёт.
    /// </summary>
    [DataField]
    public TimeSpan FullResetDelay = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Какую долю потерянного здоровья босс вернёт сразу, когда уйдёт домой.
    /// </summary>
    [DataField]
    public float ReturnHeal = 0.5f;

    /// <summary>
    /// Какую долю полного здоровья босс лечит дома за секунду, пока игроки не вернулись.
    /// </summary>
    [DataField]
    public float ReturnHealPerSecond;

    /// <summary>
    /// Эффект на обоих концах, когда босс переносится домой или обратно на арену.
    /// </summary>
    [DataField]
    public EntProtoId? ReturnEffect;

    /// <summary>
    /// Босс дерётся только на сетке своего дома: на другие не заходит, никого там не трогает и оттуда неуязвим.
    /// </summary>
    [DataField]
    public bool HomeGridOnly;

    /// <summary>
    /// Атака вокруг босса в момент его смерти.
    /// </summary>
    [DataField]
    public ProtoId<TileAttackPrototype>? DeathAttack;

    /// <summary>
    /// На какой стадии бой.
    /// </summary>
    [ViewVariables]
    public BossEncounterState State;

    /// <summary>
    /// Середина арены. Запоминается при пробуждении, до этого арена вокруг спящего босса.
    /// </summary>
    [ViewVariables]
    public EntityCoordinates Home;

    /// <summary>
    /// Главная цель.
    /// </summary>
    [ViewVariables]
    public EntityUid? Target;

    /// <summary>
    /// Кого сейчас бьёт ИИ: саму цель или машину, которую она ведёт изнутри.
    /// </summary>
    [ViewVariables]
    public EntityUid? TargetBody;

    /// <summary>
    /// Живые игроки на арене, кроме спрятавшихся там, где их ничем не достать.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> Targets = new();

    /// <summary>
    /// Все, кто был в этом бою, и когда каждый из них в последний раз был на арене или ранил босса.
    /// </summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> Participants = new();

    /// <summary>
    /// На скольких участников уже рассчитано здоровье.
    /// </summary>
    [ViewVariables]
    public int CountedParticipants = 1;

    /// <summary>
    /// Здоровье до боя.
    /// </summary>
    [ViewVariables]
    public FixedPoint2? BaseHealth;

    /// <summary>
    /// Когда снова проверить, кто на арене.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextCheck;

    /// <summary>
    /// С какого момента игрок стоит рядом со спящим боссом.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? Noticed;

    /// <summary>
    /// Когда босс проснётся.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan WakeEnd;

    /// <summary>
    /// Когда на арене в последний раз был живой игрок.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan LastTargetTime;

    /// <summary>
    /// Когда сменить цель.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTargetSwitch;

    /// <summary>
    /// Когда можно снова показать щит.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextShield;
}

/// <summary>
/// Стадия боя с боссом.
/// </summary>
public enum BossEncounterState : byte
{
    /// <summary>
    /// Спит и ждёт игроков.
    /// </summary>
    Dormant,

    /// <summary>
    /// Просыпается, но ещё не нападает.
    /// </summary>
    Waking,

    /// <summary>
    /// Дерётся.
    /// </summary>
    Fighting,

    /// <summary>
    /// Остался без противников и лечится дома. Бой продолжится, если они вернутся.
    /// </summary>
    Returning,
}
