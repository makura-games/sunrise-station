using Content.Shared.EntityEffects;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Xenobiology.EntityEffects;

/// <summary>
/// Изменяет вид гуманоида после усвоения заданной дозы реагента.
/// </summary>
public sealed partial class SpeciesMutation : EntityEffectBase<SpeciesMutation>
{
    [DataField(required: true)]
    public ProtoId<SpeciesPrototype> Species;

    [DataField]
    public float RequiredAmount = 75f;
}
