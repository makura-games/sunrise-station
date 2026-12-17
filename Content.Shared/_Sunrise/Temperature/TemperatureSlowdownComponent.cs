using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Temperature;

/// <summary>
/// Сетевой компонент замедления передвижения при снижении температуры тела.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class TemperatureSlowdownComponent : Component
{
    // Сетевой компонент замедления передвижения при снижении температуры тела.
    
    /// <summary>
    /// Текущий активный множитель скорости передвижения от переохлаждения.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float CurrentSpeedModifier = 1f;

    /// <summary>
    /// Порог температуры тела (в Кельвинах) для 1-й стадии замедления.
    /// </summary>
    [DataField]
    public float StageOneTempThreshold = 285f;

    /// <summary>
    /// Порог температуры тела (в Кельвинах) для 2-й стадии замедления.
    /// </summary>
    [DataField]
    public float StageTwoTempThreshold = 270f;

    /// <summary>
    /// Порог температуры тела (в Кельвинах) для 3-й стадии замедления.
    /// </summary>
    [DataField]
    public float StageThreeTempThreshold = 250f;

    /// <summary>
    /// Множитель скорости (ходьба и бег) на 1-й стадии переохлаждения.
    /// </summary>
    [DataField]
    public float StageOneSpeedModifier = 0.85f;

    /// <summary>
    /// Множитель скорости (ходьба и бег) на 2-й стадии переохлаждения.
    /// </summary>
    [DataField]
    public float StageTwoSpeedModifier = 0.70f;

    /// <summary>
    /// Множитель скорости (ходьба и бег) на 3-й стадии переохлаждения.
    /// </summary>
    [DataField]
    public float StageThreeSpeedModifier = 0.55f;

    /// <summary>
    /// Интервал проверки температуры тела (в секундах).
    /// </summary>
    [DataField]
    public float UpdateInterval = 0.5f;

    /// <summary>
    /// Накопленное время до следующей проверки температуры.
    /// </summary>
    public float Accumulator;
}
