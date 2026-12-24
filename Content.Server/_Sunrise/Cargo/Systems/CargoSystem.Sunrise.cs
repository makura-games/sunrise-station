using Content.Server.Cargo.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Map;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Server.Cargo.Systems;

public sealed partial class CargoSystem
{
    /// <summary>
    /// Ищет на станции свободный паллет, на который доставляют заказы.
    /// </summary>
    public bool TryGetFreePallet(Entity<StationDataComponent?> station, out EntityCoordinates point)
    {
        point = default;
        if (!Resolve(station, ref station.Comp))
            return false;

        foreach (var grid in station.Comp.Grids)
        {
            var pallets = GetFreeCargoPallets(grid, GetCargoPallets(grid, BuySellType.Buy));
            if (pallets.Count == 0)
                continue;

            point = pallets[0].Transform.Coordinates;
            return true;
        }

        return false;
    }
}
