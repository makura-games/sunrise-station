using Content.Shared.Maps;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Construction;

/// <summary>Заменяет расход материала при строительстве на указанном покрытии.</summary>
[RegisterComponent]
public sealed partial class FloorMaterialCostComponent : Component
{
    [DataField(required: true)]
    public ProtoId<StackPrototype> Material;

    [DataField(required: true)]
    public ProtoId<ContentTileDefinition> Floor;

    [DataField(required: true)]
    public int Amount;
}
