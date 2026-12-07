namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Маркер шестерёнчатого шлюза культа, способного получать резервное питание от ближайшего Маяка Вестника.
/// </summary>
[RegisterComponent]
public sealed partial class ClockworkAirlockComponent : Component
{
    /// <summary>
    /// Получает ли шлюз в данный момент питание от активного Маяка Вестника.
    /// </summary>
    [ViewVariables]
    public bool BeaconPowered;
}
