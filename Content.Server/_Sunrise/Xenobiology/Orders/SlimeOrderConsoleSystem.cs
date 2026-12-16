using System;
using System.Linq;
using Content.Server.Research.Systems;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Xenobiology.Orders;
using Content.Shared._Sunrise.Xenobiology;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Research.Components;
using Content.Shared.Station.Components;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Xenobiology.Orders;

public sealed partial class SlimeOrderConsoleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private ResearchSystem _research = default!;
    [Dependency] private SharedCargoSystem _cargo = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private List<SlimeOrderTierPrototype> _tiers = new();

    public override void Initialize()
    {
        base.Initialize();
        _tiers = ProtoMan.EnumeratePrototypes<SlimeOrderTierPrototype>()
            .Where(tier => tier.Extracts.Count > 0 && tier.OrdersPerPayout > 0)
            .ToList();

        SubscribeLocalEvent<SlimeOrderStationComponent, ComponentInit>(OnStationInit);
        SubscribeLocalEvent<SlimeOrderConsoleComponent, ComponentInit>(OnConsoleInit);
        SubscribeLocalEvent<SlimeOrderConsoleComponent, ComponentShutdown>(OnConsoleShutdown);
        SubscribeLocalEvent<SlimeOrderConsoleComponent, ResearchRegistrationChangedEvent>(OnRegistrationChanged);
        SubscribeLocalEvent<SlimeOrderConsoleComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<SlimeOrderConsoleComponent, SlimeOrderAcceptMessage>(OnAccept);
        SubscribeLocalEvent<SlimeOrderConsoleComponent, SlimeOrderSkipMessage>(OnSkip);
        SubscribeLocalEvent<SlimeOrderConsoleComponent, SlimeOrderCancelMessage>(OnCancel);
        SubscribeLocalEvent<SlimeOrderConsoleComponent, InteractUsingEvent>(OnInsertSample);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<SlimeOrderStationComponent>();
        while (query.MoveNext(out var stationUid, out var station))
        {
            if (_timing.CurTime >= station.NextRefreshTime)
                RefreshOrders(stationUid, station);
        }
    }

    public bool CanAcceptOrder(EntityUid stationUid, EntityUid consoleUid, string orderId)
    {
        if (!TryComp<SlimeOrderStationComponent>(stationUid, out var station) ||
            _station.GetOwningStation(consoleUid) != stationUid)
            return false;

        var offer = station.Offers.FirstOrDefault(order => order.OrderId == orderId);
        return offer != null && CanPayOrder(stationUid, consoleUid, offer) &&
            SlimeOrderStationSystem.CanAcceptOrder(station, offer, canPay: true);
    }

    public bool TryAcceptOrder(EntityUid stationUid, EntityUid consoleUid, string orderId)
    {
        if (!CanAcceptOrder(stationUid, consoleUid, orderId) ||
            !TryComp<SlimeOrderStationComponent>(stationUid, out var station))
            return false;

        var offer = station.Offers.First(order => order.OrderId == orderId);
        if (!SlimeOrderStationSystem.TryAcceptOrder(station, offer, consoleUid, canPay: true))
            return false;

        UpdateStationUis(stationUid, station);
        return true;
    }

    public bool CanSkipOrder(EntityUid stationUid, EntityUid consoleUid, string orderId)
    {
        if (!TryComp<SlimeOrderStationComponent>(stationUid, out var station) ||
            _station.GetOwningStation(consoleUid) != stationUid)
            return false;

        return SlimeOrderStationSystem.CanSkipOrder(station, orderId);
    }

    public bool TrySkipOrder(EntityUid stationUid, EntityUid consoleUid, string orderId)
    {
        if (!CanSkipOrder(stationUid, consoleUid, orderId) ||
            !TryComp<SlimeOrderStationComponent>(stationUid, out var station) ||
            !SlimeOrderStationSystem.TrySkipOrder(station, orderId))
            return false;

        UpdateStationUis(stationUid, station);
        return true;
    }

    public void RefreshOrders(EntityUid stationUid, SlimeOrderStationComponent station)
    {
        if (_tiers.Count == 0)
            return;

        var offers = new List<SlimeOrderOfferData>();
        var tierSchedule = BuildTierSchedule(
            _tiers.Select(tier => tier.OrdersPerPayout).ToList(),
            SlimeOrderStationComponent.OffersPerPayout);
        foreach (var payout in Enum.GetValues<SlimeOrderPayoutType>())
        {
            foreach (var tierIndex in tierSchedule)
                offers.Add(CreateOffer(offers, payout, _tiers[tierIndex]));
        }

        SlimeOrderStationSystem.RefreshCycle(station, offers, _timing.CurTime + SlimeOrderStationComponent.RefreshDelay);
        UpdateStationUis(stationUid, station);
    }

    public bool TryCompleteOrder(EntityUid stationUid, EntityUid consoleUid)
    {
        if (!TryComp<SlimeOrderStationComponent>(stationUid, out var station) ||
            station.RemainingOrders <= 0 || station.ActiveOrder == null || station.ActiveConsole != consoleUid ||
            !TryGetStagedSamples(consoleUid, out var staged) || !ManifestMatches(station.ActiveOrder.Manifest, staged))
            return false;

        var completed = station.ActiveOrder;
        if (!CanPayOrder(stationUid, consoleUid, completed))
            return false;

        foreach (var sample in staged)
        {
            _container.Remove(sample.Entity, sample.Container, force: true);
            QueueDel(sample.Entity);
        }

        PayOrder(stationUid, consoleUid, completed);
        SlimeOrderStationSystem.AddHistory(station, new SlimeOrderHistoryEntry(completed.OrderId, completed.PayoutType,
            completed.ResearchPoints, completed.Credits, completed.Manifest.ToList()));
        SlimeOrderStationSystem.CompleteActiveOrder(station);
        UpdateStationUis(stationUid, station);
        return true;
    }

    private void OnStationInit(Entity<SlimeOrderStationComponent> ent, ref ComponentInit args)
    {
        RefreshOrders(ent.Owner, ent.Comp);
    }

    private void OnConsoleInit(Entity<SlimeOrderConsoleComponent> ent, ref ComponentInit args)
    {
        for (var i = 0; i < SlimeOrderConsoleComponent.SamplesContainerCount; i++)
            _container.EnsureContainer<ContainerSlot>(ent.Owner, GetSampleContainerName(i));
    }

    private void OnConsoleShutdown(Entity<SlimeOrderConsoleComponent> ent, ref ComponentShutdown args)
    {
        var stationUid = _station.GetOwningStation(ent.Owner);
        if (stationUid == null || !TryComp<SlimeOrderStationComponent>(stationUid, out var station) || station.ActiveConsole != ent.Owner)
            return;

        ReturnSamples(ent.Owner);
        SlimeOrderStationSystem.CancelActiveOrder(station, ent.Owner);
        UpdateStationUis(stationUid.Value, station);
    }

    private void OnRegistrationChanged(Entity<SlimeOrderConsoleComponent> ent, ref ResearchRegistrationChangedEvent args)
    {
        if (TerminatingOrDeleted(ent.Owner) || _station.GetOwningStation(ent.Owner) is not { } uid ||
            !TryComp<SlimeOrderStationComponent>(uid, out var station))
            return;

        if (args.Server != null && station.ActiveConsole == ent.Owner)
            TryCompleteOrder(uid, ent.Owner);

        UpdateConsoleUi(ent.Owner, uid, station);
    }

    private void OnUiOpened(Entity<SlimeOrderConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (_station.GetOwningStation(ent.Owner) is not { } stationUid || !TryComp<SlimeOrderStationComponent>(stationUid, out var station))
            return;

        if (station.ActiveConsole == ent.Owner)
            TryCompleteOrder(stationUid, ent.Owner);

        UpdateConsoleUi(ent.Owner, stationUid, station);
    }

    private void OnAccept(Entity<SlimeOrderConsoleComponent> ent, ref SlimeOrderAcceptMessage args)
    {
        if (_station.GetOwningStation(ent.Owner) is { } stationUid)
            TryAcceptOrder(stationUid, ent.Owner, args.OrderId);
    }

    private void OnSkip(Entity<SlimeOrderConsoleComponent> ent, ref SlimeOrderSkipMessage args)
    {
        if (_station.GetOwningStation(ent.Owner) is { } stationUid)
            TrySkipOrder(stationUid, ent.Owner, args.OrderId);
    }

    private void OnCancel(Entity<SlimeOrderConsoleComponent> ent, ref SlimeOrderCancelMessage args)
    {
        if (_station.GetOwningStation(ent.Owner) is { } stationUid)
            TryCancelOrder(stationUid, ent.Owner);
    }

    public bool CanCancelOrder(EntityUid stationUid, EntityUid consoleUid)
    {
        if (!TryComp<SlimeOrderStationComponent>(stationUid, out var station) ||
            _station.GetOwningStation(consoleUid) != stationUid)
            return false;

        return SlimeOrderStationSystem.CanCancelOrder(station, consoleUid);
    }

    public bool TryCancelOrder(EntityUid stationUid, EntityUid consoleUid)
    {
        if (!CanCancelOrder(stationUid, consoleUid) ||
            !TryComp<SlimeOrderStationComponent>(stationUid, out var station))
            return false;

        ReturnSamples(consoleUid);
        if (!SlimeOrderStationSystem.CancelActiveOrder(station, consoleUid))
            return false;

        UpdateStationUis(stationUid, station);
        return true;
    }

    private void OnInsertSample(Entity<SlimeOrderConsoleComponent> ent, ref InteractUsingEvent args)
    {
        if (_station.GetOwningStation(ent.Owner) is not { } stationUid)
            return;

        args.Handled = TryInsertSample(stationUid, ent.Owner, args.User, args.Used);
    }

    public bool CanInsertSample(EntityUid stationUid, EntityUid consoleUid, EntityUid sampleUid)
    {
        if (!TryComp<SlimeOrderStationComponent>(stationUid, out var station) ||
            _station.GetOwningStation(consoleUid) != stationUid || station.ActiveConsole != consoleUid ||
            station.ActiveOrder == null || !IsUnusedExtract(sampleUid) ||
            MetaData(sampleUid).EntityPrototype?.ID is not { } prototypeId ||
            !CanAcceptSample(consoleUid, station.ActiveOrder.Manifest, prototypeId))
            return false;

        var stagedCount = 0;
        for (var i = 0; i < SlimeOrderConsoleComponent.SamplesContainerCount; i++)
        {
            if (!_container.TryGetContainer(consoleUid, GetSampleContainerName(i), out var baseContainer) ||
                baseContainer is not ContainerSlot container)
                continue;

            if (container.ContainedEntity != null)
                stagedCount++;
        }

        return stagedCount < SlimeOrderConsoleComponent.SamplesContainerCount;
    }

    public bool TryInsertSample(EntityUid stationUid, EntityUid consoleUid, EntityUid userUid, EntityUid sampleUid)
    {
        if (!TryComp<SlimeOrderStationComponent>(stationUid, out var station) ||
            _station.GetOwningStation(consoleUid) != stationUid || station.ActiveConsole != consoleUid ||
            station.ActiveOrder == null)
            return false;

        if (TryCompleteOrder(stationUid, consoleUid))
            return true;

        var prototypeId = MetaData(sampleUid).EntityPrototype?.ID;
        if (!IsUnusedExtract(sampleUid) || prototypeId == null ||
            !CanAcceptSample(consoleUid, station.ActiveOrder.Manifest, prototypeId))
        {
            _popup.PopupEntity(Loc.GetString("slime-orders-sample-unrequested"), consoleUid, userUid);
            return true;
        }

        if (!CanInsertSample(stationUid, consoleUid, sampleUid))
            return true;

        for (var i = 0; i < SlimeOrderConsoleComponent.SamplesContainerCount; i++)
        {
            if (!_container.TryGetContainer(consoleUid, GetSampleContainerName(i), out var baseContainer) ||
                baseContainer is not ContainerSlot container)
                continue;

            if (container.ContainedEntity != null)
                continue;

            if (_container.Insert(sampleUid, container))
                TryCompleteOrder(stationUid, consoleUid);
            else
                _popup.PopupEntity(Loc.GetString("slime-orders-sample-insert-failed"), consoleUid, userUid);
            UpdateStationUis(stationUid, station);
            return true;
        }

        return true;
    }

    private bool HasResearchServer(EntityUid consoleUid)
    {
        return TryComp<ResearchClientComponent>(consoleUid, out var client) &&
               _research.TryGetClientServer(consoleUid, out _, out _, client);
    }

    internal static List<int> BuildTierSchedule(
        IReadOnlyList<int> ordersPerTier,
        int offerCount)
    {
        if (offerCount <= 0 || ordersPerTier.Any(count => count < 0) || ordersPerTier.Sum() != offerCount)
            return new List<int>();

        return Enumerable.Range(0, ordersPerTier.Count)
            .SelectMany(tierIndex => Enumerable.Repeat(tierIndex, ordersPerTier[tierIndex]))
            .ToList();
    }

    private SlimeOrderOfferData CreateOffer(
        List<SlimeOrderOfferData> currentOffers,
        SlimeOrderPayoutType payout,
        SlimeOrderTierPrototype tier)
    {
        var extract = tier.Extracts[_random.Next(tier.Extracts.Count)];
        var minimumAmount = Math.Clamp(tier.MinExtractAmount, 1, SlimeOrderConsoleComponent.SamplesContainerCount);
        var maximumAmount = Math.Clamp(tier.MaxExtractAmount, minimumAmount, SlimeOrderConsoleComponent.SamplesContainerCount);
        var amount = tier.GroupPoints > 0 ? minimumAmount : _random.Next(minimumAmount, maximumAmount + 1);
        var points = payout == SlimeOrderPayoutType.Credits ? 0 : tier.PointOverrides.GetValueOrDefault(extract, tier.ResearchPoints);
        var entry = new SlimeOrderManifestEntry(extract, amount);
        if (payout != SlimeOrderPayoutType.Credits && _random.Prob(0.25f))
        {
            if (tier.BulkPoints.TryGetValue(extract, out var bulkPoints) && maximumAmount >= 5)
            {
                entry.Amount = 5;
                points = bulkPoints;
            }
            else if (tier.GroupPoints > 0 && minimumAmount <= 3 && maximumAmount >= 3)
            {
                var anyTier = tier.AnyGroupPoints > 0 && _random.Prob(0.33f);
                var allowed = anyTier
                    ? _tiers.SelectMany(candidate => candidate.Extracts)
                    : tier.Extracts.Where(id => !tier.BulkPoints.ContainsKey(id));
                entry = new SlimeOrderManifestEntry(anyTier ? "slime-orders-any" : "slime-orders-same-tier", 3)
                {
                    Alternatives = allowed.Select(id => id.ToString()).ToArray(),
                };
                points = anyTier ? tier.AnyGroupPoints : tier.GroupPoints;
            }
        }

        var credits = payout == SlimeOrderPayoutType.Points ? 0 : tier.Credits;
        if (payout == SlimeOrderPayoutType.Both)
        {
            points /= 2;
            credits /= 2;
        }

        string id;
        do
        {
            id = $"XB{_random.Next(0, 100000):D5}";
        } while (currentOffers.Any(order => order.OrderId == id));

        return new SlimeOrderOfferData(id, tier.ID, payout, [entry], points, credits);
    }

    private bool CanPayOrder(EntityUid stationUid, EntityUid consoleUid, SlimeOrderOfferData order)
    {
        if (order.ResearchPoints > 0 && !HasResearchServer(consoleUid))
            return false;

        return order.Credits <= 0 || HasComp<StationBankAccountComponent>(stationUid);
    }

    private void PayOrder(EntityUid stationUid, EntityUid consoleUid, SlimeOrderOfferData order)
    {
        if (order.ResearchPoints > 0 && TryComp<ResearchClientComponent>(consoleUid, out var client) &&
            _research.TryGetClientServer(consoleUid, out var server, out var serverComponent, client))
            _research.ModifyServerResearchPoints(server.Value, order.ResearchPoints, serverComponent);

        if (order.Credits > 0 && TryComp<StationBankAccountComponent>(stationUid, out var bank))
            _cargo.UpdateBankAccount((stationUid, bank), order.Credits, "Science");
    }

    private bool IsUnusedExtract(EntityUid sample) =>
        TryComp<SlimeExtractComponent>(sample, out var extract) && extract.RemainingUses > 0 &&
        !HasComp<SlimeExtractActiveReactionComponent>(sample);

    private bool CanAcceptSample(EntityUid consoleUid, List<SlimeOrderManifestEntry> manifest, string prototypeId)
    {
        if (!TryGetStagedSamples(consoleUid, out var staged))
            return false;

        if (manifest.Count == 1 && manifest[0].Alternatives is { } allowed)
            return staged.Count < manifest[0].Amount && allowed.Contains(prototypeId);

        var required = manifest.Where(entry => entry.ExtractPrototype == prototypeId).Sum(entry => entry.Amount);
        var deposited = staged.Count(entry => MetaData(entry.Entity).EntityPrototype?.ID == prototypeId);
        return deposited < required;
    }

    private bool TryGetStagedSamples(EntityUid consoleUid, out List<(EntityUid Entity, ContainerSlot Container)> samples)
    {
        samples = new List<(EntityUid, ContainerSlot)>();
        for (var i = 0; i < SlimeOrderConsoleComponent.SamplesContainerCount; i++)
        {
            if (!_container.TryGetContainer(consoleUid, GetSampleContainerName(i), out var baseContainer) ||
                baseContainer is not ContainerSlot container)
                continue;

            if (container.ContainedEntity is { } entity)
                samples.Add((entity, container));
        }

        return true;
    }

    private bool ManifestMatches(List<SlimeOrderManifestEntry> manifest, List<(EntityUid Entity, ContainerSlot Container)> samples)
    {
        return SlimeOrderManifest.MatchesExactly(manifest, samples
            .Select(sample => MetaData(sample.Entity).EntityPrototype?.ID ?? string.Empty));
    }

    private void ReturnSamples(EntityUid consoleUid)
    {
        var coordinates = Transform(consoleUid).Coordinates;
        if (!TryGetStagedSamples(consoleUid, out var samples))
            return;

        foreach (var sample in samples)
        {
            if (_container.Remove(sample.Entity, sample.Container, force: true))
                _transform.SetCoordinates(sample.Entity, coordinates);
        }
    }

    private void UpdateStationUis(EntityUid stationUid, SlimeOrderStationComponent station)
    {
        var query = EntityQueryEnumerator<SlimeOrderConsoleComponent>();
        while (query.MoveNext(out var consoleUid, out _))
        {
            if (_station.GetOwningStation(consoleUid) == stationUid)
                UpdateConsoleUi(consoleUid, stationUid, station);
        }
    }

    private void UpdateConsoleUi(EntityUid consoleUid, EntityUid stationUid, SlimeOrderStationComponent station)
    {
        var staged = new List<SlimeOrderManifestEntry>();
        if (station.ActiveConsole == consoleUid && TryGetStagedSamples(consoleUid, out var samples))
        {
            foreach (var sample in samples)
            {
                var id = MetaData(sample.Entity).EntityPrototype?.ID;
                if (id != null)
                    staged.Add(new SlimeOrderManifestEntry(id, 1));
            }
        }

        var state = new SlimeOrderConsoleBuiState(
            station.Offers.Where(order => !station.SkippedOrderIds.Contains(order.OrderId)).ToList(),
            station.History.ToList(),
            station.RemainingOrders,
            TimeSpan.FromTicks(Math.Max(0, (station.NextRefreshTime - _timing.CurTime).Ticks)),
            HasResearchServer(consoleUid),
            station.ActiveOrder != null && station.ActiveConsole != consoleUid,
            station.ActiveConsole == consoleUid ? station.ActiveOrder : null,
            staged);
        _ui.SetUiState(consoleUid, SlimeOrderConsoleUiKey.Key, state);
    }

    private static string GetSampleContainerName(int index) => $"{SlimeOrderConsoleComponent.SamplesContainerPrefix}{index + 1}";
}
