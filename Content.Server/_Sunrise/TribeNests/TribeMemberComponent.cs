namespace Content.Server._Sunrise.TribeNests;

/// <summary>
/// Член племени. Гнездо не трогает его, пока он жив, даже если он без сознания.
/// </summary>
[RegisterComponent, Access(typeof(TribeNestSystem))]
public sealed partial class TribeMemberComponent : Component
{
    /// <summary>
    /// Гнездо, у которого он вылупился. Пусто у тех, кто появился без яйца.
    /// </summary>
    [ViewVariables]
    public EntityUid? Nest;
}
