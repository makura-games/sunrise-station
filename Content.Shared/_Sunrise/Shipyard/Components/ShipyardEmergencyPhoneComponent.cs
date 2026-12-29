using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Shipyard.Components;

/// <summary>
/// Телефон вызова эвакуатора для купленных шаттлов определённой верфи.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ShipyardEmergencyPhoneComponent : Component
{
    /// <summary>
    /// Группа верфи, шаттлами которой разрешено управлять с телефона.
    /// </summary>
    [DataField(required: true)]
    public string VesselGroup = default!;

    /// <summary>
    /// Продолжительность разговора с диспетчером.
    /// </summary>
    [DataField]
    public TimeSpan CallDuration = TimeSpan.FromSeconds(21);

    /// <summary>
    /// Минимальное расстояние от края основного грида станции для вызова эвакуатора.
    /// </summary>
    [DataField(required: true)]
    public float MinimumDistance;

    /// <summary>
    /// Доля уплаченной цены, возвращаемая при аварийной продаже.
    /// </summary>
    [DataField(required: true)]
    public float SellRate;

    /// <summary>
    /// Время прибытия эвакуатора после завершения разговора.
    /// </summary>
    [DataField(required: true)]
    public TimeSpan SaleDelay;

    /// <summary>
    /// Текущий собеседник диспетчера; используется сервером для блокировки повторного вызова.
    /// </summary>
    public EntityUid? Caller;
}
