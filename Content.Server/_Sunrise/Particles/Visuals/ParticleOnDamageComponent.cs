using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Particles;

/// <summary>
/// Проигрывает оркестры частиц при получении урона и при разрушении сущности.
/// </summary>
[RegisterComponent, Access(typeof(ParticleOnDamageSystem))]
public sealed partial class ParticleOnDamageComponent : Component
{
    /// <summary>Реакция поверхности. Без неё материал определяется по составу или набору модификаторов урона.</summary>
    [DataField]
    public ProtoId<ParticleMaterialReactionPrototype>? Material;

    /// <summary>Оркестр попадания вместо оркестра из реакции материала.</summary>
    [DataField]
    public ProtoId<ParticleOrchestraPrototype>? ImpactOrchestra;

    /// <summary>Оркестр разрушения вместо оркестра из реакции материала.</summary>
    [DataField]
    public ProtoId<ParticleOrchestraPrototype>? DestructionOrchestra;

    /// <summary>Брать ли оркестр разрушения из реакции материала.</summary>
    [DataField]
    public bool UseMaterialDestruction;

    /// <summary>Наименьший полученный урон, при котором показывается попадание.</summary>
    [DataField]
    public float MinimumImpactDamage = 1f;

    /// <summary>Наименьший интервал между попаданиями по одной сущности.</summary>
    [DataField]
    public TimeSpan ImpactCooldown = TimeSpan.FromSeconds(0.08);

    [DataField]
    public float ImpactIntensity = 1f;

    [DataField]
    public float DestructionIntensity = 1f;

    /// <summary>Оттенок обоих оркестров.</summary>
    [DataField]
    public Color? ColorOverride;

    public TimeSpan NextImpactTime;

    /// <summary>Точка контакта из <see cref="ParticleDamageImpactEvent"/>, действует только в тике <see cref="ContactTick"/>.</summary>
    public Vector2 ContactPosition;

    public Vector2 ContactMovement;

    public GameTick ContactTick;
}
