using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._Sunrise.Xenobiology.Orders;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Xenobiology;

[TestFixture]
public sealed class SlimeOrderPrototypeTest : GameTest
{
    private const string OrdersConsolePrototype = "SunriseXenobiologyOrdersConsole";

    [Test]
    public async Task OrderConsoleUsesAllExtractsAndStationState()
    {
        var prototypes = Server.ResolveDependency<IPrototypeManager>();
        var entities = Server.ResolveDependency<IEntityManager>();

        await Server.WaitAssertion(() =>
        {
            var tiers = prototypes.EnumeratePrototypes<SlimeOrderTierPrototype>().ToList();
            Assert.That(tiers, Has.Count.EqualTo(4));
            Assert.That(tiers.Sum(tier => tier.Extracts.Count), Is.EqualTo(25));
            Assert.That(tiers.All(tier => tier.Weight > 0 && tier.ResearchPoints > 0 && tier.Credits > 0), Is.True);
            Assert.That(prototypes.HasIndex<EntityPrototype>(OrdersConsolePrototype), Is.True);

            var stationUid = entities.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            var station = entities.GetComponent<SlimeOrderStationComponent>(stationUid);
            Assert.That(station.RemainingOrders, Is.EqualTo(10));
            Assert.That(station.Offers, Has.Count.EqualTo(30));
            Assert.That(station.Offers.Count(order => order.PayoutType == SlimeOrderPayoutType.Points), Is.EqualTo(10));
            Assert.That(station.Offers.Count(order => order.PayoutType == SlimeOrderPayoutType.Credits), Is.EqualTo(10));
            Assert.That(station.Offers.Count(order => order.PayoutType == SlimeOrderPayoutType.Both), Is.EqualTo(10));
            entities.DeleteEntity(stationUid);
        });
    }
}
