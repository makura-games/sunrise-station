using Content.Shared.Maps;
using Robust.Shared.Prototypes;
using Content.Server._Sunrise.Construction;
using Content.Server.Construction.Components;
using Content.Shared.Construction.Steps;
using Content.Shared.Stacks;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

// ReSharper disable once CheckNamespace
namespace Content.Server.Construction;

public sealed partial class ConstructionSystem
{
    [Dependency] private SharedMapSystem _constructionMaps = default!;
    [Dependency] private ITileDefinitionManager _constructionTiles = default!;

    /// <summary>Пересчитывает расход материала для текущей постройки без изменения общего графа.</summary>
    private bool ValidateInsertStep(Entity<ConstructionComponent> target,
        EntityInsertConstructionGraphStep step, EntityUid item, out int amount)
    {
        amount = 0;
        if (step is MaterialConstructionGraphStep material)
        {
            amount = material.Amount;
            if (TryComp<FloorMaterialCostComponent>(target, out var cost) && cost.Amount > 0 &&
                material.MaterialPrototypeId == cost.Material && IsOnFloor(target.Owner, cost.Floor))
            {
                amount = cost.Amount;
                return TryComp<StackComponent>(item, out var stack) &&
                       stack.StackTypeId == material.MaterialPrototypeId && stack.Count >= amount;
            }
        }

        return step.EntityValid(item, EntityManager, Factory);
    }

    private bool IsOnFloor(EntityUid uid, ProtoId<ContentTileDefinition> floor)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        if (!_constructionTiles.TryGetDefinition(floor, out var tileDef))
            return false;

        var tile = _constructionMaps.CoordinatesToTile(gridUid, grid, xform.Coordinates);
        return _constructionMaps.GetTileRef(gridUid, grid, tile).Tile.TypeId == tileDef.TileId;
    }
}
