using System.Linq;
using Content.Server._Sunrise.Shipyard;
using Content.Server._Sunrise.Shipyard.Components;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Shipyard.Components;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests._Sunrise.Shipyard;

public sealed partial class ShipyardSystemTest
{
    [Test]
    public async Task RerollCommandReplacesSharedOffers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var shipyard = entities.System<ShipyardSystem>();
        EntityUid station = default;
        EntityUid second = default;
        object original = default!;

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity("ShipyardTestStation", MapCoordinates.Nullspace);
            entities.System<StationSystem>().AddGridToStation(station, map.Grid);
            var first = entities.SpawnEntity("SunriseShipyardDiscountTestConsole", map.GridCoords);
            second = entities.SpawnEntity("SunriseShipyardDiscountTestConsole", map.GridCoords);
            shipyard.GetAvailableVessels((first, null));
            original = entities.GetComponent<ShipyardDiscountsComponent>(station).Pools.Values.Single();
            server.ResolveDependency<IConsoleHost>().ExecuteCommand($"shipyarddisountreroll {entities.GetNetEntity(first)}");
        });

        await server.WaitAssertion(() =>
        {
            var pools = entities.GetComponent<ShipyardDiscountsComponent>(station).Pools;
            Assert.That(pools.Count, Is.EqualTo(1));
            Assert.That(pools.Values.Single(), Is.Not.SameAs(original));
            Assert.That(shipyard.GetAvailableVessels((second, null)).Count(offer => offer.DiscountPercent > 0), Is.EqualTo(3));
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task RerollAllDeduplicatesConsolesAndPreservesReservations(bool pendingPurchase)
    {
        // Общая команда затрагивает все станции; проверяем её на отдельной паре без состояния других тестов.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Fresh = true, Destructive = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var shipyard = entities.System<ShipyardSystem>();
        EntityUid station = default;
        EntityUid first = default;
        object original = default!;
        var count = -1;
        var skipped = -1;

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity("ShipyardTestStation", MapCoordinates.Nullspace);
            entities.System<StationSystem>().AddGridToStation(station, map.Grid);
            first = entities.SpawnEntity("SunriseShipyardDiscountTestConsole", map.GridCoords);
            entities.SpawnEntity("SunriseShipyardDiscountTestConsole", map.GridCoords);
            var actor = entities.SpawnEntity("MobHuman", map.GridCoords);
            var offer = shipyard.GetAvailableVessels((first, null)).First(data => data.DiscountPercent > 0);
            original = entities.GetComponent<ShipyardDiscountsComponent>(station).Pools.Values.Single();
            if (pendingPurchase)
            {
                entities.AddComponent<ShipyardCurrencyAccountComponent>(station).Balances["SalvageTicket"] = InitialBalance;
                entities.GetComponent<ShipyardConsoleComponent>(first).PurchaseDelay = System.TimeSpan.FromMinutes(1);
                shipyard.TryPurchase((first, null), actor, offer.Id, offer.Price);
            }

            count = shipyard.RerollAllDiscounts(out skipped);
        });

        await server.WaitAssertion(() =>
        {
            var current = entities.GetComponent<ShipyardDiscountsComponent>(station).Pools.Values.Single();
            Assert.That(count, Is.EqualTo(pendingPurchase ? 0 : 1));
            Assert.That(skipped, Is.EqualTo(pendingPurchase ? 1 : 0));
            Assert.That(ReferenceEquals(current, original), Is.EqualTo(pendingPurchase));
            if (pendingPurchase)
                Assert.That(current.Values.Count(offer => offer.ReservedBy != null), Is.EqualTo(1));
        });
        await server.WaitPost(() => entities.DeleteEntity(first));
        await pair.CleanReturnAsync();
    }
}
