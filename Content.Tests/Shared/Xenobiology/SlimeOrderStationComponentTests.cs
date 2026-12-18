using Content.Shared._Sunrise.Xenobiology.Orders;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.Tests.Shared.Xenobiology;

[TestFixture]
public sealed class SlimeOrderStationComponentTests
{
    [Test]
    public void LimitsMatchOrderDesign()
    {
        Assert.That(SlimeOrderStationComponent.OffersPerPayout, Is.EqualTo(10));
        Assert.That(SlimeOrderStationComponent.CompletedOrdersPerCycle, Is.EqualTo(10));
        Assert.That(SlimeOrderStationComponent.HistoryLimit, Is.EqualTo(20));
        Assert.That(SlimeOrderConsoleComponent.SamplesContainerCount, Is.EqualTo(5));
    }

    [Test]
    public void HistoryKeepsOnlyTheNewestEntries()
    {
        var station = new SlimeOrderStationComponent();

        for (var i = 0; i < SlimeOrderStationComponent.HistoryLimit + 1; i++)
            SlimeOrderStationSystem.AddHistory(station, new SlimeOrderHistoryEntry(i.ToString(), SlimeOrderPayoutType.Points, 1, 0,
                [new SlimeOrderManifestEntry("SunriseSlimeExtractGray", 1)]));

        Assert.That(station.History, Has.Count.EqualTo(SlimeOrderStationComponent.HistoryLimit));
        Assert.That(station.History[0].OrderId, Is.EqualTo("1"));
        Assert.That(station.History[^1].OrderId, Is.EqualTo("20"));
    }

    [Test]
    public void CompletingActiveOrderConsumesOneSharedQuotaEntry()
    {
        var station = new SlimeOrderStationComponent();
        var offer = new SlimeOrderOfferData("XB12345", "Common", SlimeOrderPayoutType.Credits,
            [new SlimeOrderManifestEntry("SunriseSlimeExtractGray", 1)], 0, 100);
        station.Offers.Add(offer);
        Assert.That(SlimeOrderStationSystem.TryAcceptOrder(station, offer, new EntityUid(1), true), Is.True);

        Assert.That(SlimeOrderStationSystem.CompleteActiveOrder(station), Is.True);
        Assert.That(station.RemainingOrders, Is.EqualTo(9));
        Assert.That(station.ActiveOrder, Is.Null);
        Assert.That(station.ActiveConsole, Is.Null);
    }

    [Test]
    public void CancellingActiveOrderReleasesConsoleWithoutConsumingQuota()
    {
        var station = new SlimeOrderStationComponent();
        var console = new EntityUid(1);
        var offer = new SlimeOrderOfferData("XB12345", "Common", SlimeOrderPayoutType.Credits,
            [new SlimeOrderManifestEntry("SunriseSlimeExtractGray", 1)], 0, 100);
        station.Offers.Add(offer);
        Assert.That(SlimeOrderStationSystem.TryAcceptOrder(station, offer, console, true), Is.True);

        Assert.That(SlimeOrderStationSystem.CancelActiveOrder(station, console), Is.True);
        Assert.That(station.RemainingOrders, Is.EqualTo(SlimeOrderStationComponent.CompletedOrdersPerCycle));
        Assert.That(station.ActiveOrder, Is.Null);
        Assert.That(station.ActiveConsole, Is.Null);
    }
}
