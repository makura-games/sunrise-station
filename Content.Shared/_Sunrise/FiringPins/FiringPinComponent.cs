namespace Content.Shared._Sunrise.FiringPins;

[RegisterComponent]
public sealed partial class FiringPinComponent : Component
{
    /// <summary>
    /// What kind of pin is this? determines what guns it fits in
    /// </summary>
    [DataField]
    public string PinType = "Rifle";

    /// <summary>
    /// Allows insertion into any unlocked firing pin holder.
    /// </summary>
    [DataField]
    public bool Universal;
}
