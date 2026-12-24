using System;
using System.Collections.Generic;
using Content.Server._Sunrise.Xenobiology.Orders;
using Content.Shared._Sunrise.Xenobiology.Orders;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.Tests.Shared.Xenobiology;

[TestFixture]
public sealed class SlimeOrderStationBehaviorTests
{
    [Test]
    public void TierScheduleUsesConfiguredCountsAndFillsOnePayoutCategory()
    {
        var schedule = SlimeOrderConsoleSystem.BuildTierSchedule([5, 3, 1, 1], SlimeOrderStationComponent.OffersPerPayout);

        Assert.That(schedule, Has.Count.EqualTo(10));
        Assert.That(schedule.FindAll(tier => tier == 0), Has.Count.EqualTo(5));
        Assert.That(schedule.FindAll(tier => tier == 1), Has.Count.EqualTo(3));
        Assert.That(schedule.FindAll(tier => tier == 2), Has.Count.EqualTo(1));
        Assert.That(schedule.FindAll(tier => tier == 3), Has.Count.EqualTo(1));
    }

    [Test]
    public void SkipDoesNotConsumeQuotaAndCannotSkipActiveOrder()
    {
        var station = new SlimeOrderStationComponent();
        var offer = MakeOffer("XB10001", SlimeOrderPayoutType.Credits);
        station.Offers.Add(offer);

        Assert.That(SlimeOrderStationSystem.TrySkipOrder(station, offer.OrderId), Is.True);
        Assert.That(station.RemainingOrders, Is.EqualTo(10));
        Assert.That(SlimeOrderStationSystem.TryAcceptOrder(station, offer, new EntityUid(1), true), Is.False);

        var activeOffer = MakeOffer("XB10002", SlimeOrderPayoutType.Credits);
        station.Offers.Add(activeOffer);
        Assert.That(SlimeOrderStationSystem.TryAcceptOrder(station, activeOffer, new EntityUid(2), true), Is.True);
        Assert.That(SlimeOrderStationSystem.TrySkipOrder(station, activeOffer.OrderId), Is.False);
    }

    [Test]
    public void RefreshResetsQuotaButPreservesAcceptedOrder()
    {
        var station = new SlimeOrderStationComponent { RemainingOrders = 2 };
        var active = MakeOffer("XB10003", SlimeOrderPayoutType.Credits);
        station.ActiveOrder = active;
        station.ActiveConsole = new EntityUid(3);

        SlimeOrderStationSystem.RefreshCycle(station, new List<SlimeOrderOfferData>(), TimeSpan.FromMinutes(8));

        Assert.That(station.RemainingOrders, Is.EqualTo(10));
        Assert.That(station.ActiveOrder, Is.SameAs(active));
        Assert.That(station.ActiveConsole, Is.EqualTo(new EntityUid(3)));
    }

    private static SlimeOrderOfferData MakeOffer(string id, SlimeOrderPayoutType payout)
    {
        return new SlimeOrderOfferData(id, "Common", payout,
            [new SlimeOrderManifestEntry("SunriseSlimeExtractGray", 1)], 0, 100);
    }
}
