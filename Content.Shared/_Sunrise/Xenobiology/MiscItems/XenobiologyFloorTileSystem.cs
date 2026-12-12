using Content.Shared.Coordinates;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared._Sunrise.Xenobiology.MiscItems;

public sealed partial class XenobiologyFloorTileSystem : EntitySystem
{
    [Dependency] private SharedStackSystem _stackSystem = default!;
    
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<XenobiologyFloorTileComponent, AfterInteractEvent>(OnAfterInteract);
    }

    private void OnAfterInteract(Entity<XenobiologyFloorTileComponent> entity, ref AfterInteractEvent args)
    {
        if (!args.CanReach)
            return;

        args.Handled = TryUse(entity, args.ClickLocation);
    }

    private bool TryUse(Entity<XenobiologyFloorTileComponent> tile, EntityCoordinates coordinates)
    {
        if (!CanUse())
            return false;

        if (!_stackSystem.TryUse(tile.Owner, 1))
            return false;

        PredictedSpawnAtPosition(tile.Comp.Entity.Id, coordinates.AlignWithClosestGridTile());
        return true;
    }

    private bool CanUse() => true;
}
