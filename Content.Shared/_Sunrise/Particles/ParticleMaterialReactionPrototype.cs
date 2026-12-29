using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Materials;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Описывает, как поверхность из материала выглядит при разных видах урона.
/// </summary>
[Prototype]
public sealed partial class ParticleMaterialReactionPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Физические материалы, по которым реакция подбирается автоматически.</summary>
    [DataField]
    public HashSet<ProtoId<MaterialPrototype>> Materials { get; private set; } = [];

    /// <summary>Наборы модификаторов урона, по которым реакция подбирается, если состав сущности неизвестен.</summary>
    [DataField]
    public HashSet<ProtoId<DamageModifierSetPrototype>> DamageModifiers { get; private set; } = [];

    /// <summary>Оркестр для механических ударов.</summary>
    [DataField]
    public ProtoId<ParticleOrchestraPrototype>? KineticImpactOrchestra { get; private set; }

    /// <summary>Оркестр для лазеров, плазмы и другого преимущественно теплового урона.</summary>
    [DataField]
    public ProtoId<ParticleOrchestraPrototype>? EnergyImpactOrchestra { get; private set; }

    /// <summary>Оркестр для урона электричеством.</summary>
    [DataField]
    public ProtoId<ParticleOrchestraPrototype>? ElectricalImpactOrchestra { get; private set; }

    /// <summary>Оркестр при разрушении сущности из этого материала.</summary>
    [DataField]
    public ProtoId<ParticleOrchestraPrototype>? DestructionOrchestra { get; private set; }
}
