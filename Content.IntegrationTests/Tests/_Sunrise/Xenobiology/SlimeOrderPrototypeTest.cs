using System.Linq;
using System.Collections.Generic;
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
            Assert.That(tiers.All(tier => tier.OrdersPerPayout > 0 && tier.ResearchPoints > 0 && tier.Credits > 0), Is.True);
            Assert.That(prototypes.HasIndex<EntityPrototype>(OrdersConsolePrototype), Is.True);

            var stationUid = entities.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            var station = entities.GetComponent<SlimeOrderStationComponent>(stationUid);
            Assert.That(station.RemainingOrders, Is.EqualTo(10));
            Assert.That(station.Offers, Has.Count.EqualTo(30));
            Assert.That(station.Offers.Count(order => order.PayoutType == SlimeOrderPayoutType.Points), Is.EqualTo(10));
            Assert.That(station.Offers.Count(order => order.PayoutType == SlimeOrderPayoutType.Credits), Is.EqualTo(10));
            Assert.That(station.Offers.Count(order => order.PayoutType == SlimeOrderPayoutType.Both), Is.EqualTo(10));
            foreach (var payout in System.Enum.GetValues<SlimeOrderPayoutType>())
            {
                var offers = station.Offers.Where(order => order.PayoutType == payout).ToList();
                Assert.That(offers.Count(order => order.Tier == "SunriseSlimeOrderTierCommon"), Is.EqualTo(5));
                Assert.That(offers.Count(order => order.Tier == "SunriseSlimeOrderTierMid"), Is.EqualTo(3));
                Assert.That(offers.Count(order => order.Tier == "SunriseSlimeOrderTierRare"), Is.EqualTo(1));
                Assert.That(offers.Count(order => order.Tier == "SunriseSlimeOrderTierHigh"), Is.EqualTo(1));
                foreach (var offer in offers)
                {
                    var tier = tiers.Single(candidate => candidate.ID == offer.Tier);
                    Assert.That(offer.Manifest.Single().Amount, Is.InRange(tier.MinExtractAmount, tier.MaxExtractAmount));
                    var entry = offer.Manifest.Single();
                    var points = entry.Amount switch
                    {
                        1 => tier.PointOverrides.GetValueOrDefault(entry.ExtractPrototype, tier.ResearchPoints),
                        3 => entry.ExtractPrototype == "slime-orders-any" ? tier.AnyGroupPoints : tier.GroupPoints,
                        5 => tier.BulkPoints[entry.ExtractPrototype],
                        _ => -1,
                    };
                    Assert.That(points, Is.Positive);
                    if (entry.Amount == 3)
                    {
                        Assert.That(entry.Alternatives, Is.Not.Empty);
                        Assert.That(SlimeOrderManifest.MatchesExactly(offer.Manifest, entry.Alternatives!.Take(3)));
                    }
                    Assert.That(offer.ResearchPoints, Is.EqualTo(payout == SlimeOrderPayoutType.Credits ? 0 :
                        payout == SlimeOrderPayoutType.Both ? points / 2 : points));
                    Assert.That(offer.Credits, Is.EqualTo(payout == SlimeOrderPayoutType.Points ? 0 :
                        payout == SlimeOrderPayoutType.Both ? tier.Credits / 2 : tier.Credits));
                }
            }
            entities.DeleteEntity(stationUid);
        });
    }
}
