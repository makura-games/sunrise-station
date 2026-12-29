#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Content.Server._Sunrise.Shipyard;
using Content.Server._Sunrise.Shipyard.Components;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Shipyard.BUI;
using Content.Shared._Sunrise.Shipyard.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests._Sunrise.Shipyard;

public sealed partial class ShipyardSystemTest
{
    [TestPrototypes]
    private const string DiscountPrototypes = """
        - type: entity
          id: SunriseShipyardDiscountTestConsole
          parent: ShipyardTestConsole
          components:
          - type: ShipyardConsole
            vesselGroup: discountTest
            currencyStackType: SalvageTicket
            discountCount: 3
            discountChance: 1
            purchaseDelay: 0
            saleDelay: 0

        - type: shipyardVessel
          id: SunriseShipyardDiscountTestA
          parent: ShipyardTestVessel
          group: discountTest
          maxDiscount: 0.5
          sellRate: 0.25

        - type: shipyardVessel
          id: SunriseShipyardDiscountTestB
          parent: SunriseShipyardDiscountTestA
          sellRate: 0.5

        - type: shipyardVessel
          id: SunriseShipyardDiscountTestC
          parent: SunriseShipyardDiscountTestB

        - type: shipyardVessel
          id: SunriseShipyardDiscountTestD
          parent: SunriseShipyardDiscountTestB
        """;

    [TestCase(3, 1f, 3)]
    [TestCase(0, 1f, 0)]
    [TestCase(3, 0f, 0)]
    public async Task DiscountOffersAreBoundedSharedAndStable(int count, float chance, int expectedCount)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var shipyard = entities.System<ShipyardSystem>();
        List<ShipyardVesselData> initial = default!;
        List<ShipyardVesselData> repeated = default!;
        List<ShipyardVesselData> shared = default!;

        await server.WaitPost(() =>
        {
            var station = entities.SpawnEntity("ShipyardTestStation", MapCoordinates.Nullspace);
            entities.System<StationSystem>().AddGridToStation(station, map.Grid);
            var first = entities.SpawnEntity("SunriseShipyardDiscountTestConsole", map.GridCoords);
            var second = entities.SpawnEntity("SunriseShipyardDiscountTestConsole", map.GridCoords);
            foreach (var console in new[] { first, second })
            {
                var component = entities.GetComponent<ShipyardConsoleComponent>(console);
                component.DiscountCount = count;
                component.DiscountChance = chance;
            }

            initial = shipyard.GetAvailableVessels((first, null));
            repeated = shipyard.GetAvailableVessels((first, null));
            shared = shipyard.GetAvailableVessels((second, null));
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(initial.Count, Is.EqualTo(4));
            Assert.That(initial.Count(offer => offer.DiscountPercent > 0), Is.EqualTo(expectedCount));
            Assert.That(repeated, Is.EquivalentTo(initial));
            Assert.That(shared, Is.EquivalentTo(initial));
            foreach (var offer in initial)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(offer.DiscountPercent, Is.InRange(0, 50));
                    Assert.That(offer.OriginalPrice, Is.EqualTo(VesselPrice));
                    Assert.That(offer.Price, Is.EqualTo((int) Math.Ceiling(VesselPrice * (100 - offer.DiscountPercent) / 100d)));
                    Assert.That(offer.SellRate, Is.EqualTo(offer.Id.Id == "SunriseShipyardDiscountTestA" ? 0.25f : 0.5f));
                });
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DiscountIsReservedAcrossConsolesAndRestoredOnCancellation()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var shipyard = entities.System<ShipyardSystem>();
        EntityUid station = default;
        EntityUid first = default;
        EntityUid second = default;
        ShipyardVesselData offer = default;
        var purchased = false;
        var duplicate = true;
        var reserved = false;
        var reservedBalance = 0;

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity("ShipyardTestStation", MapCoordinates.Nullspace);
            entities.System<StationSystem>().AddGridToStation(station, map.Grid);
            first = entities.SpawnEntity("SunriseShipyardDiscountTestConsole", map.GridCoords);
            second = entities.SpawnEntity("SunriseShipyardDiscountTestConsole", map.GridCoords);
            var actor = entities.SpawnEntity("MobHuman", map.GridCoords);
            var account = entities.AddComponent<ShipyardCurrencyAccountComponent>(station);
            account.Balances["SalvageTicket"] = InitialBalance;
            offer = shipyard.GetAvailableVessels((first, null)).First(data => data.DiscountPercent > 0);
            purchased = shipyard.TryPurchase((first, null), actor, offer.Id, offer.Price);
            reserved = shipyard.GetAvailableVessels((second, null)).Single(data => data.Id == offer.Id).DiscountReserved;
            duplicate = shipyard.TryPurchase((second, null), actor, offer.Id, offer.Price);
            reservedBalance = account.Balances["SalvageTicket"];
            entities.GetComponent<ShipyardConsoleComponent>(first).CurrencyStackType = "Steel";
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var restored = shipyard.GetAvailableVessels((second, null)).Single(data => data.Id == offer.Id);
            Assert.Multiple(() =>
            {
                Assert.That(purchased, Is.True);
                Assert.That(duplicate, Is.False);
                Assert.That(reserved, Is.True);
                Assert.That(reservedBalance, Is.EqualTo(InitialBalance - offer.Price));
                Assert.That(entities.GetComponent<ShipyardCurrencyAccountComponent>(station).Balances["SalvageTicket"], Is.EqualTo(InitialBalance));
                Assert.That(restored, Is.EqualTo(offer));
                Assert.That(entities.GetComponent<ShipyardConsoleComponent>(first).CurrentShuttle, Is.Null);
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DiscountAppliesOnceAndSaleUsesAmountPaid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var shipyard = entities.System<ShipyardSystem>();
        EntityUid station = default;
        EntityUid first = default;
        EntityUid second = default;
        EntityUid actor = default;
        ShipyardVesselData offer = default;
        var purchased = false;
        var stalePurchase = true;
        var saleQueued = false;

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity("ShipyardTestStation", MapCoordinates.Nullspace);
            entities.System<StationSystem>().AddGridToStation(station, map.Grid);
            first = entities.SpawnEntity("SunriseShipyardDiscountTestConsole", map.GridCoords);
            second = entities.SpawnEntity("SunriseShipyardDiscountTestConsole", map.GridCoords);
            actor = entities.SpawnEntity("MobHuman", map.GridCoords);
            entities.AddComponent<ShipyardCurrencyAccountComponent>(station).Balances["SalvageTicket"] = InitialBalance;
            offer = shipyard.GetAvailableVessels((first, null)).First(data => data.DiscountPercent > 0);
            purchased = shipyard.TryPurchase((first, null), actor, offer.Id, offer.Price);
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var component = entities.GetComponent<ShipyardConsoleComponent>(first);
            var afterPurchase = shipyard.GetAvailableVessels((second, null)).Single(data => data.Id == offer.Id);
            Assert.Multiple(() =>
            {
                Assert.That(purchased, Is.True);
                Assert.That(component.CurrentShuttle, Is.Not.Null);
                Assert.That(component.CurrentShuttlePrice, Is.EqualTo(offer.Price));
                Assert.That(afterPurchase.DiscountPercent, Is.Zero);
                Assert.That(afterPurchase.Price, Is.EqualTo(VesselPrice));
                Assert.That(entities.GetComponent<ShipyardCurrencyAccountComponent>(station).Balances["SalvageTicket"], Is.EqualTo(InitialBalance - offer.Price));
            });
        });
        await server.WaitPost(() =>
        {
            stalePurchase = shipyard.TryPurchase((second, null), actor, offer.Id, offer.Price);
            saleQueued = shipyard.TrySell((first, null), actor);
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var refund = (int) Math.Round(offer.Price * (double) offer.SellRate);
            Assert.Multiple(() =>
            {
                Assert.That(stalePurchase, Is.False);
                Assert.That(saleQueued, Is.True);
                Assert.That(entities.GetComponent<ShipyardConsoleComponent>(first).CurrentShuttle, Is.Null);
                Assert.That(entities.GetComponent<ShipyardCurrencyAccountComponent>(station).Balances["SalvageTicket"], Is.EqualTo(InitialBalance - offer.Price + refund));
                Assert.That(shipyard.GetAvailableVessels((first, null)).Single(data => data.Id == offer.Id).DiscountPercent, Is.Zero);
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DiscountPoolsAreSeparateForStationsAndCurrencies()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var firstMap = await pair.CreateTestMap();
        var secondMap = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        EntityUid firstStation = default;
        EntityUid secondStation = default;

        await server.WaitPost(() =>
        {
            var shipyard = entities.System<ShipyardSystem>();
            firstStation = entities.SpawnEntity("ShipyardTestStation", MapCoordinates.Nullspace);
            secondStation = entities.SpawnEntity("ShipyardTestStation", MapCoordinates.Nullspace);
            entities.System<StationSystem>().AddGridToStation(firstStation, firstMap.Grid);
            entities.System<StationSystem>().AddGridToStation(secondStation, secondMap.Grid);
            var first = entities.SpawnEntity("SunriseShipyardDiscountTestConsole", firstMap.GridCoords);
            var second = entities.SpawnEntity("SunriseShipyardDiscountTestConsole", secondMap.GridCoords);
            shipyard.GetAvailableVessels((first, null));
            shipyard.GetAvailableVessels((second, null));
            entities.GetComponent<ShipyardConsoleComponent>(first).CurrencyStackType = "Steel";
            shipyard.GetAvailableVessels((first, null));
        });

        await server.WaitAssertion(() =>
        {
            var first = entities.GetComponent<ShipyardDiscountsComponent>(firstStation);
            var second = entities.GetComponent<ShipyardDiscountsComponent>(secondStation);
            Assert.That(first.Pools.Count, Is.EqualTo(2));
            Assert.That(second.Pools.Count, Is.EqualTo(1));
            Assert.That(first.Pools.Values.First(), Is.Not.SameAs(second.Pools.Values.First()));
        });
        await pair.CleanReturnAsync();
    }
}
