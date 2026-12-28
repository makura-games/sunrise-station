using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Добавляет энергетическому клинку вспышку зажигания и тепловой след на конструкциях.
/// </summary>
[RegisterComponent]
public sealed partial class EnergySwordParticleVisualsComponent : Component
{
    /// <summary>Одноразовый оркестр, проигрываемый вдоль клинка при включении.</summary>
    [DataField]
    public ProtoId<ParticleOrchestraPrototype> IgnitionOrchestra = "EnergySwordIgnition";

    /// <summary>Одноразовый оркестр на цели, по которой попал включённый клинок.</summary>
    [DataField]
    public ProtoId<ParticleOrchestraPrototype> HeatMarkOrchestra = "EnergySwordHeatMark";

    /// <summary>Цели, на которых клинок оставляет тепловой след. Без списка след не появляется.</summary>
    [DataField]
    public EntityWhitelist? HeatMarkWhitelist;

    /// <summary>Положение следа между центром тайла цели (0) и его краем со стороны атакующего (1).</summary>
    [DataField]
    public float HeatMarkEdgeInset = 0.42f;
}
