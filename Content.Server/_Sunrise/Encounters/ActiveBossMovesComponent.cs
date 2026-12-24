namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Босс в бою: выбирает и выполняет приёмы. Снятие компонента обрывает приём на любой стадии.
/// </summary>
[RegisterComponent, Access(typeof(BossMoveSystem))]
public sealed partial class ActiveBossMovesComponent : Component
{
    /// <summary>
    /// Собственные часы: на паузе стоят. От них отсчитаны все остальные моменты.
    /// </summary>
    [ViewVariables]
    public TimeSpan Time;

    /// <summary>
    /// Когда выбирать следующий приём.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextMove;

    /// <summary>
    /// Когда проверить, видна ли главная цель.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextSightCheck;

    /// <summary>
    /// Когда босс видел главную цель в последний раз.
    /// </summary>
    [ViewVariables]
    public TimeSpan TargetSeen;

    /// <summary>
    /// Когда остынет приём, который недавно выполнялся.
    /// </summary>
    [ViewVariables]
    public Dictionary<BossMoveEntry, TimeSpan> Cooldowns = new();

    /// <summary>
    /// Выполняемый приём. Приём, запущенный серией, лежит над ней, и серия ждёт его конца.
    /// </summary>
    [ViewVariables]
    public List<BossMoveFrame> Frames = new();

    /// <summary>
    /// Доля оставшегося здоровья.
    /// </summary>
    [ViewVariables]
    public float Health = 1f;

    /// <summary>
    /// Ярость от 0 до 1.
    /// </summary>
    [ViewVariables]
    public float Rage;

    /// <summary>
    /// Во сколько раз изменить следующую паузу.
    /// </summary>
    [ViewVariables]
    public float PauseMultiplier = 1f;

    /// <summary>
    /// Сколько преследователей уже выпустил текущий приём вместе с вложенными.
    /// </summary>
    [ViewVariables]
    public int ChasersStarted;

    /// <summary>
    /// Что боссу сейчас запрещено.
    /// </summary>
    [ViewVariables]
    public BossStance Stance;

    /// <summary>
    /// ИИ выключил приём, и его надо включить обратно.
    /// </summary>
    [ViewVariables]
    public bool AiDisabled;

    /// <summary>
    /// Столкновения выключил приём, и их надо включить обратно.
    /// </summary>
    [ViewVariables]
    public bool CollisionDisabled;
}
