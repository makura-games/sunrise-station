using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Задаёт фоновые частицы аномалии и частицы её импульсов.
/// </summary>
[RegisterComponent]
public sealed partial class AnomalyParticleVisualsComponent : Component
{
    [DataField]
    public bool Enabled = true;

    /// <summary>Постоянный фоновый оркестр, интенсивность растёт с тяжестью аномалии.</summary>
    [DataField]
    public ProtoId<ParticleOrchestraPrototype> AmbientOrchestra = "AnomalyAmbient";

    /// <summary>Одноразовый оркестр обычного и сверхкритического импульса.</summary>
    [DataField]
    public ProtoId<ParticleOrchestraPrototype> PulseOrchestra = "AnomalyPulse";

    [DataField]
    public float AmbientIntensity = 0.55f;

    [DataField]
    public float PulseIntensity = 0.8f;

    /// <summary>Множитель интенсивности импульса при сверхкритическом состоянии.</summary>
    [DataField]
    public float SupercriticalIntensityMultiplier = 1.85f;

    /// <summary>Красить ли оба оркестра в цвет точечного света аномалии.</summary>
    [DataField]
    public bool TintFromPointLight;
}
