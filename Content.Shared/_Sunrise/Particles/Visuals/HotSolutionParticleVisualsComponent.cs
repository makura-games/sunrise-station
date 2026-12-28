using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Включает пар над сущностью, пока её раствор достаточно горячий.
/// </summary>
[RegisterComponent]
public sealed partial class HotSolutionParticleVisualsComponent : Component
{
    /// <summary>Имя раствора, температура которого управляет эффектом.</summary>
    [DataField(required: true)]
    public string Solution = string.Empty;

    [DataField]
    public ProtoId<ParticleOrchestraPrototype> Orchestra = "HotSolutionSteam";

    /// <summary>Температура в кельвинах, с которой появляется пар.</summary>
    [DataField]
    public float MinimumTemperature = 315f;

    /// <summary>Температура в кельвинах, при которой пар достигает полной интенсивности.</summary>
    [DataField]
    public float FullIntensityTemperature = 365f;
}
