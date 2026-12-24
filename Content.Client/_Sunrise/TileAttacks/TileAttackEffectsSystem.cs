using Content.Shared._Sunrise.TileAttacks;
using Robust.Shared.Map.Components;

namespace Content.Client._Sunrise.TileAttacks;

/// <summary>
/// Показывает эффекты больших атак клиентскими сущностями.
/// </summary>
public sealed partial class TileAttackEffectsSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<TileAttackEffectsEvent>(OnEffects);
    }

    private void OnEffects(TileAttackEffectsEvent args)
    {
        if (!TryGetEntity(args.Grid, out var grid) || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        foreach (var tile in args.Tiles)
        {
            Spawn(args.Effect, _map.GridTileToLocal(grid.Value, gridComp, tile));
        }
    }
}
