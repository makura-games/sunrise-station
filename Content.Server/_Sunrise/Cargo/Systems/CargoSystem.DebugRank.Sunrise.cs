namespace Content.Server.Cargo.Systems;

public sealed partial class CargoSystem
{
    public void RefreshRankMarkets(EntityUid station)
    {
        UpdateOrders(station);
    }
}
