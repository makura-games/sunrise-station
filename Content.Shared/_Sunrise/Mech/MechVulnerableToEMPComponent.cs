using Content.Shared.Damage;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Mech;

/// <summary>
/// Делает мех уязвимым к электромагнитным импульсам
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MechVulnerableToEMPComponent : Component
{
    [ViewVariables]
    public TimeSpan NextPulseTime;

    [DataField]
    public TimeSpan CooldownTime = TimeSpan.FromSeconds(6);

    [DataField]
    public DamageSpecifier EmpDamage = new()
    {
        DamageDict = new()
        {
            { "Shock", 25f },
        }
    };

    /// <summary>
    /// Оркестр частиц, который проигрывается при каждом импульсе урона от ЭМИ.
    /// </summary>
    [DataField]
    public ProtoId<ParticleOrchestraPrototype> EmpParticleOrchestra = "EmpDisabledSparks";
}
