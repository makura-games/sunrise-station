using System;
using System.Collections.Generic;
using Content.Shared._Sunrise.Xenobiology.Orders;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.Tests.Shared.Xenobiology;

[TestFixture]
public sealed class SlimeOrderStationBehaviorTests
{
    [Test]
    public void SkipDoesNotConsumeQuotaAndCannotSkipActiveOrder()
    {
        var station = new SlimeOrderStationComponent();
        var offer = MakeOffer("XB10001", SlimeOrderPayoutType.Credits);
        station.Offers.Add(offer);

        Assert.That(station.TrySkipOrder(offer.OrderId), Is.True);
        Assert.That(station.RemainingOrders, Is.EqualTo(10));
        Assert.That(station.TryAcceptOrder(offer, new EntityUid(1), true), Is.False);

        var activeOffer = MakeOffer("XB10002", SlimeOrderPayoutType.Credits);
        station.Offers.Add(activeOffer);
        Assert.That(station.TryAcceptOrder(activeOffer, new EntityUid(2), true), Is.True);
        Assert.That(station.TrySkipOrder(activeOffer.OrderId), Is.False);
    }

    [Test]
    public void RefreshResetsQuotaButPreservesAcceptedOrder()
    {
        var station = new SlimeOrderStationComponent { RemainingOrders = 2 };
        var active = MakeOffer("XB10003", SlimeOrderPayoutType.Credits);
        station.ActiveOrder = active;
        station.ActiveConsole = new EntityUid(3);

        station.RefreshCycle(new List<SlimeOrderOfferData>(), TimeSpan.FromMinutes(8));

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
