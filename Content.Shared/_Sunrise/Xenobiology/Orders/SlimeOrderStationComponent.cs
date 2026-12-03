using System;
using System.Collections.Generic;
using System.Linq;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Xenobiology.Orders;

[Prototype]
public sealed partial class SlimeOrderTierPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<EntProtoId> Extracts = new();

    [DataField]
    public int OrdersPerPayout = 1;

    [DataField]
    public int MinExtractAmount = 1;

    [DataField]
    public int MaxExtractAmount = 5;

    [DataField]
    public int ResearchPoints;

    [DataField]
    public int Credits;
}

[Serializable, NetSerializable]
public enum SlimeOrderPayoutType : byte
{
    Points,
    Credits,
    Both,
}

[Serializable, NetSerializable]
public sealed class SlimeOrderManifestEntry
{
    public string ExtractPrototype;
    public int Amount;

    public SlimeOrderManifestEntry(string extractPrototype, int amount)
    {
        ExtractPrototype = extractPrototype;
        Amount = amount;
    }
}

public static class SlimeOrderManifest
{
    public static bool MatchesExactly(IReadOnlyList<SlimeOrderManifestEntry> manifest, IEnumerable<string> actualPrototypeIds)
    {
        var required = new Dictionary<string, int>();
        foreach (var entry in manifest)
        {
            if (entry.Amount <= 0)
                return false;

            required[entry.ExtractPrototype] = required.GetValueOrDefault(entry.ExtractPrototype) + entry.Amount;
        }

        var actual = new Dictionary<string, int>();
        foreach (var prototypeId in actualPrototypeIds)
            actual[prototypeId] = actual.GetValueOrDefault(prototypeId) + 1;

        return required.Count == actual.Count && required.All(entry => actual.GetValueOrDefault(entry.Key) == entry.Value);
    }
}

[Serializable, NetSerializable]
public sealed class SlimeOrderOfferData
{
    public string OrderId;
    public string Tier;
    public SlimeOrderPayoutType PayoutType;
    public List<SlimeOrderManifestEntry> Manifest;
    public int ResearchPoints;
    public int Credits;

    public SlimeOrderOfferData(string orderId, string tier, SlimeOrderPayoutType payoutType,
        List<SlimeOrderManifestEntry> manifest, int researchPoints, int credits)
    {
        OrderId = orderId;
        Tier = tier;
        PayoutType = payoutType;
        Manifest = manifest;
        ResearchPoints = researchPoints;
        Credits = credits;
    }
}

[Serializable, NetSerializable]
public sealed class SlimeOrderHistoryEntry
{
    public string OrderId;
    public SlimeOrderPayoutType PayoutType;
    public int ResearchPoints;
    public int Credits;
    public List<SlimeOrderManifestEntry> Manifest;

    public SlimeOrderHistoryEntry(string orderId, SlimeOrderPayoutType payoutType, int researchPoints, int credits,
        List<SlimeOrderManifestEntry> manifest)
    {
        OrderId = orderId;
        PayoutType = payoutType;
        ResearchPoints = researchPoints;
        Credits = credits;
        Manifest = manifest;
    }
}

[RegisterComponent]
public sealed partial class SlimeOrderStationComponent : Component
{
    public const int OffersPerPayout = 10;
    public const int CompletedOrdersPerCycle = 10;
    public const int HistoryLimit = 20;
    public static readonly TimeSpan RefreshDelay = TimeSpan.FromMinutes(8);

    [DataField]
    public int RemainingOrders = CompletedOrdersPerCycle;

    [DataField]
    public TimeSpan NextRefreshTime;

    [DataField]
    public List<SlimeOrderOfferData> Offers = new();

    [DataField]
    public List<string> SkippedOrderIds = new();

    [DataField]
    public SlimeOrderOfferData? ActiveOrder;

    [DataField]
    public EntityUid? ActiveConsole;

    [DataField]
    public List<SlimeOrderHistoryEntry> History = new();

    public bool TryAcceptOrder(SlimeOrderOfferData offer, EntityUid consoleUid, bool hasResearchServer)
    {
        if (RemainingOrders <= 0 || ActiveOrder != null || SkippedOrderIds.Contains(offer.OrderId) ||
            Offers.All(candidate => candidate.OrderId != offer.OrderId) ||
            (offer.PayoutType != SlimeOrderPayoutType.Credits && !hasResearchServer))
            return false;

        ActiveOrder = offer;
        ActiveConsole = consoleUid;
        return true;
    }

    public bool TrySkipOrder(string orderId)
    {
        if (ActiveOrder?.OrderId == orderId || SkippedOrderIds.Contains(orderId) ||
            Offers.All(candidate => candidate.OrderId != orderId))
            return false;

        SkippedOrderIds.Add(orderId);
        return true;
    }

    public void RefreshCycle(List<SlimeOrderOfferData> offers, TimeSpan nextRefreshTime)
    {
        RemainingOrders = CompletedOrdersPerCycle;
        SkippedOrderIds.Clear();
        Offers = offers;
        NextRefreshTime = nextRefreshTime;
    }

    public bool CompleteActiveOrder()
    {
        if (RemainingOrders <= 0 || ActiveOrder == null)
            return false;

        RemainingOrders--;
        ActiveOrder = null;
        ActiveConsole = null;
        return true;
    }

    public void AddHistory(SlimeOrderHistoryEntry entry)
    {
        History.Add(entry);
        if (History.Count > HistoryLimit)
            History.RemoveRange(0, History.Count - HistoryLimit);
    }
}

[RegisterComponent]
public sealed partial class SlimeOrderConsoleComponent : Component
{
    public const string SamplesContainerPrefix = "slime_order_sample_";
    public const int SamplesContainerCount = 5;
}

[Serializable, NetSerializable]
public enum SlimeOrderConsoleUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class SlimeOrderConsoleBuiState : BoundUserInterfaceState
{
    public List<SlimeOrderOfferData> Offers;
    public List<SlimeOrderHistoryEntry> History;
    public int RemainingOrders;
    public TimeSpan UntilRefresh;
    public bool CanTakeResearchOrders;
    public bool IsBusy;
    public SlimeOrderOfferData? ActiveOrder;
    public List<SlimeOrderManifestEntry> StagedSamples;

    public SlimeOrderConsoleBuiState(List<SlimeOrderOfferData> offers, List<SlimeOrderHistoryEntry> history,
        int remainingOrders, TimeSpan untilRefresh, bool canTakeResearchOrders, bool isBusy,
        SlimeOrderOfferData? activeOrder, List<SlimeOrderManifestEntry> stagedSamples)
    {
        Offers = offers;
        History = history;
        RemainingOrders = remainingOrders;
        UntilRefresh = untilRefresh;
        CanTakeResearchOrders = canTakeResearchOrders;
        IsBusy = isBusy;
        ActiveOrder = activeOrder;
        StagedSamples = stagedSamples;
    }
}

[Serializable, NetSerializable]
public sealed class SlimeOrderAcceptMessage : BoundUserInterfaceMessage
{
    public string OrderId;

    public SlimeOrderAcceptMessage(string orderId)
    {
        OrderId = orderId;
    }
}

[Serializable, NetSerializable]
public sealed class SlimeOrderSkipMessage : BoundUserInterfaceMessage
{
    public string OrderId;

    public SlimeOrderSkipMessage(string orderId)
    {
        OrderId = orderId;
    }
}
