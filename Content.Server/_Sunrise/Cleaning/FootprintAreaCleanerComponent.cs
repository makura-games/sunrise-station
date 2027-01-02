using System.Numerics;

namespace Content.Server._Sunrise.Cleaning;

/// <summary>
/// Моет лужи и следы на тайлах, по которым проезжает сущность.
/// </summary>
[RegisterComponent]
public sealed partial class FootprintAreaCleanerComponent : Component
{
    [DataField]
    public bool Enabled = true;

    /// <summary>
    /// Через какое пройденное расстояние проверять тайл.
    /// </summary>
    [DataField]
    public float Interval = 0.5f;

    /// <summary>
    /// Где тайл проверялся в последний раз.
    /// </summary>
    [ViewVariables]
    public Vector2 LastStepPosition = Vector2.Zero;
}
