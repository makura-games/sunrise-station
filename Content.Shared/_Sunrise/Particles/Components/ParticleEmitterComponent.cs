using Content.Shared._Sunrise.Particles;

namespace Content.Shared._Sunrise.Particles.Components;

/// <summary>
/// Держит оркестры частиц включёнными, пока сущность существует на клиенте.
/// </summary>
[RegisterComponent]
public sealed partial class ParticleEmitterComponent : Component
{
    /// <summary>Управляемые оркестры, которые работают, пока сущность существует.</summary>
    [DataField(required: true)]
    public List<ParticleOrchestraSpecifier> Orchestras = [];
}
