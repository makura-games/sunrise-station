using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Полностью останавливает передвижение сущностей в поле временного стазиса.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkTimeSlowedComponent : Component
{
    /// <summary>
    /// Время окончания заморозки, если импульс купола её не продлит.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField]
    public TimeSpan ExpiresAt = TimeSpan.Zero;

    /// <summary>
    /// Множитель скорости ходьбы и бега во время стазиса.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float SpeedModifier = 0.15f;

    /// <summary>
    /// Множитель частоты ближних атак во время стазиса.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float AttackRateModifier = 0.33f;

    /// <summary>
    /// Обновил ли клиент локальное состояние движения после истечения срока.
    /// </summary>
    [ViewVariables]
    public bool ClientExpired;
}
