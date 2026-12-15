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
