namespace Content.Shared._Sunrise.RadialConstruction;

/// <summary>
/// Учитывает незавершённую постройку в квоте её конечного рецепта.
/// </summary>
[RegisterComponent]
public sealed partial class RadialConstructionInProgressComponent : Component
{
    [DataField]
    public string ConstructionId = string.Empty;
}
