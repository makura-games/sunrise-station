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
}
