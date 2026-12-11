namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Держит оркестры частиц включёнными, пока брошенная сущность находится в полёте.
/// </summary>
[RegisterComponent]
public sealed partial class ParticleOnThrownComponent : Component
{
    [DataField(required: true)]
    public List<ParticleOrchestraSpecifier> Orchestras = [];
}
