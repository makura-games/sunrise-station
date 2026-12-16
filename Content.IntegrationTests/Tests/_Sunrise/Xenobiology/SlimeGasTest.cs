using System.Linq;
using Content.IntegrationTests.Tests.Atmos;
using Content.Server._Sunrise.Xenobiology.Orders;
using Content.Server.Research.Systems;
using Content.Shared._Sunrise.Xenobiology.Orders;
using Content.Shared.Research.Components;
using Content.Shared.Station.Components;
using Content.Shared.Atmos;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Tests;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Sunrise.Xenobiology;

public sealed class SlimeGasTest : AtmosTest
{
    protected override ResPath? TestMapPath => new("Maps/Test/Atmospherics/tile_atmosphere_test_room.yml");

    [Test]
    public async Task OrderPaysOnceAfterReconnect()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetMarker(SEntMan.AllEntities<TestMarkerComponent>(), "source", out var source));
            var transform = SEntMan.GetComponent<TransformComponent>(source);
            var position = transform.Coordinates;
            var station = SEntMan.SpawnEntity("StandardNanotrasenStation", Robust.Shared.Map.MapCoordinates.Nullspace);
            SEntMan.EnsureComponent<StationMemberComponent>(transform.GridUid!.Value).Station = station;
            var console = SEntMan.SpawnEntity("SunriseXenobiologyOrdersConsole", position);
            var server = SEntMan.SpawnEntity("ResearchAndDevelopmentServer", position);
            var research = Server.System<ResearchSystem>();
            var orders = Server.System<SlimeOrderConsoleSystem>();
            var state = SEntMan.GetComponent<SlimeOrderStationComponent>(station);
            var offer = state.Offers.First(o => o.PayoutType == SlimeOrderPayoutType.Points);
            var database = SEntMan.GetComponent<ResearchServerComponent>(server);
            var points = database.Points;

            research.UnregisterClient(console);
            Assert.That(orders.CanAcceptOrder(station, console, offer.OrderId), Is.False);
            research.RegisterClient(console, server);
            Assert.That(orders.TryAcceptOrder(station, console, offer.OrderId));
            research.UnregisterClient(console);
            var entry = offer.Manifest.Single();
            for (var i = 0; i < entry.Amount; i++)
            {
                var extract = SEntMan.SpawnEntity(entry.Alternatives?.First() ?? entry.ExtractPrototype, position);
                Assert.That(orders.TryInsertSample(station, console, source, extract));
            }

            Assert.That(state.ActiveOrder, Is.Not.Null);
            Assert.That(database.Points, Is.EqualTo(points));
            research.RegisterClient(console, server);
            Assert.That(state.ActiveOrder, Is.Null);
            Assert.That(state.RemainingOrders, Is.EqualTo(9));
            research.UnregisterClient(console);
            research.RegisterClient(console, server);
            Assert.That(database.Points, Is.EqualTo(points + offer.ResearchPoints));
            SEntMan.DeleteEntity(console);
            SEntMan.DeleteEntity(server);
            SEntMan.RemoveComponent<StationMemberComponent>(transform.GridUid.Value);
            SEntMan.DeleteEntity(station);
        });
    }

    [Test]
    public async Task ExtractsReleaseGasIntoRoom()
    {
        var solutions = Server.System<SharedSolutionContainerSystem>();
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetMarker(SEntMan.AllEntities<TestMarkerComponent>(), "source", out var source));
            var position = SEntMan.GetComponent<TransformComponent>(source).Coordinates;
            foreach (var (id, reagent) in new[]
            {
                ("SunriseSlimeExtractAzure", "Water"),
                ("SunriseSlimeExtractDarkBlue", "Plasma"),
                ("SunriseSlimeExtractHealium", "Water"),
            })
            {
                var extract = SEntMan.SpawnEntity(id, position);
                Assert.That(solutions.TryGetSolution(extract, "slimeExtractInput", out var input, out _));
                Assert.That(solutions.TryAddReagent(input!.Value, reagent, 15));
            }
        });

        await Pair.RunTicksSync(200);
        await Server.WaitAssertion(() =>
        {
            float Total(Gas gas) => RelevantAtmos.Comp.Tiles.Values.Sum(tile => tile.Air?.GetMoles(gas) ?? 0f);
            Assert.That(Total(Gas.Oxygen), Is.EqualTo(55f).Within(0.1f));
            Assert.That(Total(Gas.Frezon), Is.EqualTo(35f).Within(0.1f));
            Assert.That(Total(Gas.Healium), Is.EqualTo(35f).Within(0.1f));
        });
    }
}
