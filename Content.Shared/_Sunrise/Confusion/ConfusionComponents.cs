using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.Confusion;

/// <summary>
/// Статус-эффект смятения, перенаправляющий шаги с вероятностью, зависящей от оставшегося времени.
/// </summary>
[RegisterComponent]
public sealed partial class ConfusionStatusEffectComponent : Component
{
    /// <summary>Оставшаяся длительность источника, ниже которой смятение не проявляется.</summary>
    [DataField]
    public TimeSpan Threshold;

    /// <summary>Максимальная сила источника в секундах смятения; null не ограничивает её.</summary>
    [DataField]
    public TimeSpan? MaxStrength;
}

/// <summary>
/// Периодически накладывает <c>StatusEffectConfusion</c> на носителя родительского статус-эффекта
/// редкими приступами по правилам SS13 (например, при сильном опьянении или кровопотере).
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class PeriodicConfusionComponent : Component
{
    /// <summary>Минимальная оставшаяся длительность родительского статус-эффекта для срабатывания.</summary>
    [DataField]
    public TimeSpan Threshold;

    /// <summary>Интервал между проверками приступа.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(2);

    /// <summary>Вероятность приступа на каждой проверке.</summary>
    [DataField]
    public float Probability = 0.05f;

    /// <summary>Длительность накладываемого смятения.</summary>
    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(6);

    /// <summary>Верхняя граница длительности смятения при накопительном режиме.</summary>
    [DataField]
    public TimeSpan? MaxDuration;

    /// <summary>При true добавляет длительность к текущему смятению с учётом <see cref="MaxDuration"/>.</summary>
    [DataField]
    public bool Additive;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTick;
}

/// <summary>
/// Предсказываемое направление текущего шага при смятении.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ConfusedComponent : Component
{
    [DataField, AutoNetworkedField]
    public Angle Rotation;

    /// <summary>При сильном смятении угол задаёт направление шага независимо от ввода.</summary>
    [DataField, AutoNetworkedField]
    public bool AbsoluteDirection;

    /// <summary>Время следующего шага; один шаг соответствует одному тайлу при текущей скорости.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextDirectionChange;
}
