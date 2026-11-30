namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>Защита модели меха от обращения Ратваром.</summary>
[RegisterComponent]
public sealed partial class ClockworkMechProtectionComponent : Component
{
    /// <summary>Сообщение об отказе обращения.</summary>
    [DataField]
    public string Popup = "clockwork-mech-honkmother-protection";
}
