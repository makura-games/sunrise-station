using Content.Server._Sunrise.Encounters.Moves;

namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Приём вместе с условиями, при которых босс его выбирает.
/// </summary>
[DataDefinition]
public sealed partial class BossMoveEntry
{
    /// <summary>
    /// Сам приём.
    /// </summary>
    [DataField(required: true)]
    public BossMove Move = default!;

    /// <summary>
    /// С каким шансом выбирается подходящий приём, 1 — всегда.
    /// </summary>
    [DataField]
    public float Chance = 1f;

    /// <summary>
    /// Сколько прибавляет к шансу полная ярость.
    /// </summary>
    [DataField]
    public float ChancePerRage;

    /// <summary>
    /// Наименьшая ярость.
    /// </summary>
    [DataField]
    public float MinRage;

    /// <summary>
    /// Наибольшая доля оставшегося здоровья: 0.5 — только во второй половине боя.
    /// </summary>
    [DataField]
    public float MaxHealth = 1f;

    /// <summary>
    /// Цель должна быть не ближе стольких тайлов.
    /// </summary>
    [DataField]
    public float? MinRange;

    /// <summary>
    /// Цель должна быть не дальше стольких тайлов.
    /// </summary>
    [DataField]
    public float? MaxRange;

    /// <summary>
    /// Босс должен видеть цель.
    /// </summary>
    [DataField]
    public bool LineOfSight;

    /// <summary>
    /// Босс должен не видеть свою главную цель уже столько времени.
    /// </summary>
    [DataField]
    public TimeSpan? HiddenFor;

    /// <summary>
    /// Сколько времени после своего окончания приём не повторяется.
    /// </summary>
    [DataField]
    public TimeSpan Cooldown;

    /// <summary>
    /// Добавка к <see cref="Cooldown"/> при полной ярости, обычно отрицательная.
    /// </summary>
    [DataField]
    public TimeSpan CooldownPerRage;

    /// <summary>
    /// С каким шансом приём направлен не на главную цель, а на другого противника.
    /// </summary>
    [DataField]
    public float OtherTargetChance;

    /// <summary>
    /// Во сколько раз после этого приёма меняется пауза. Множители вложенных приёмов перемножаются.
    /// </summary>
    [DataField]
    public float PauseMultiplier = 1f;
}
