using Content.Shared.Botany.Components;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Xenobiology.EntityEffects;

/// <summary>
/// Выполняет случайную мутацию растений рядом с источником эффекта.
/// </summary>
public sealed partial class SunriseSlimePlantMutationArea : EntityEffectBase<SunriseSlimePlantMutationArea>
{
    [DataField]
    public float Range = 5f;

    [DataField]
    public ProtoId<RandomPlantMutationListPrototype> MutationTable = "RandomPlantMutations";

    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) =>
        Loc.GetString("entity-effect-guidebook-slime-plant-mutation-area", ("range", Range));
}
