using System.Collections.Generic;
using System.Linq;
using Robust.Shared.GameObjects;

namespace Content.Shared._Sunrise.Xenobiology.Orders;

public sealed class SlimeOrderStationSystem : EntitySystem
{
    public static bool TryAcceptOrder(SlimeOrderStationComponent station, SlimeOrderOfferData offer,
        EntityUid consoleUid, bool canPay)
    {
        if (!canPay || station.RemainingOrders <= 0 || station.ActiveOrder != null ||
            station.SkippedOrderIds.Contains(offer.OrderId) ||
            station.Offers.All(candidate => candidate.OrderId != offer.OrderId))
            return false;

        station.ActiveOrder = offer;
        station.ActiveConsole = consoleUid;
        return true;
    }

    public static bool TrySkipOrder(SlimeOrderStationComponent station, string orderId)
    {
        if (station.ActiveOrder?.OrderId == orderId || station.SkippedOrderIds.Contains(orderId) ||
            station.Offers.All(candidate => candidate.OrderId != orderId))
            return false;

        station.SkippedOrderIds.Add(orderId);
        return true;
    }

    public static void RefreshCycle(SlimeOrderStationComponent station, List<SlimeOrderOfferData> offers,
        System.TimeSpan nextRefreshTime)
    {
        station.RemainingOrders = SlimeOrderStationComponent.CompletedOrdersPerCycle;
        station.SkippedOrderIds.Clear();
        station.Offers = offers;
        station.NextRefreshTime = nextRefreshTime;
    }

    public static bool CompleteActiveOrder(SlimeOrderStationComponent station)
    {
        if (station.RemainingOrders <= 0 || station.ActiveOrder == null)
            return false;

        station.RemainingOrders--;
        station.ActiveOrder = null;
        station.ActiveConsole = null;
        return true;
    }

    public static bool CancelActiveOrder(SlimeOrderStationComponent station, EntityUid consoleUid)
    {
        if (station.ActiveOrder == null || station.ActiveConsole != consoleUid)
            return false;

        station.ActiveOrder = null;
        station.ActiveConsole = null;
        return true;
    }

    public static void AddHistory(SlimeOrderStationComponent station, SlimeOrderHistoryEntry entry)
    {
        station.History.Add(entry);
        if (station.History.Count > SlimeOrderStationComponent.HistoryLimit)
            station.History.RemoveRange(0, station.History.Count - SlimeOrderStationComponent.HistoryLimit);
    }
}
