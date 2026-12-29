using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.Shuttles;
using Content.Server.Shuttles.Components;
using Content.Server._Sunrise.Shipyard.Components;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared._Sunrise.Shipyard.Events;
using Content.Shared._Sunrise.Shipyard.Prototypes;
using Content.Shared.Administration.Logs;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Database;
using Content.Shared.Station.Components;
using Content.Shared.Stacks;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Shipyard;

public sealed partial class ShipyardSystem
{
    // Покупка, временная карта и доставка шаттла к станции.

    private void OnPurchase(Entity<ShipyardConsoleComponent> ent, ref ShipyardConsolePurchaseMessage args)
    {
        if (!args.Actor.IsValid())
            return;

        TryPurchase(ent.AsNullable(), args.Actor, args.VesselId, args.ExpectedPrice);
    }

    /// <summary>
    /// Проверяет возможность покупки и резервирует средства до доставки выбранного судна.
    /// </summary>
    public bool TryPurchase(Entity<ShipyardConsoleComponent?> ent, EntityUid user,
        ProtoId<ShipyardVesselPrototype> vesselId, int? expectedPrice = null)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        Entity<ShipyardConsoleComponent> console = (ent.Owner, ent.Comp);
        EnsureDiscountPool(console);
        if (!CanPurchase(console, user, vesselId, expectedPrice, out var context, out var reason))
        {
            var currency = context.CurrencyStackType is { } currencyType
                ? Loc.GetString(_prototype.Index(currencyType).Name) : string.Empty;
            Deny(console, user, reason, ("cost", context.Price), ("currency", currency));
            return false;
        }

        return DoPurchase(console, user, context);
    }

    private bool CanPurchase(
        Entity<ShipyardConsoleComponent> ent,
        EntityUid user,
        ProtoId<ShipyardVesselPrototype> vesselId,
        int? expectedPrice,
        out PurchaseContext context,
        [NotNullWhen(false)] out string? reason)
    {
        context = default;
        reason = null;

        if (!Exists(user) || !_interaction.InRangeAndAccessible((user, null), (ent.Owner, null)))
            reason = "interaction-system-user-interaction-cannot-reach";
        else if (!_access.IsAllowed(user, ent))
            reason = "shipyard-console-access-denied";
        else if (IsConsoleBroken(ent))
            reason = "shipyard-console-broken";
        else if (HasPendingAction(ent.Owner))
            reason = "shipyard-console-action-pending";
        else if (ent.Comp.CurrentShuttle is { } current && Exists(current))
            reason = "shipyard-console-sell-first";

        if (reason != null)
            return false;

        if (!TryGetVessel(ent.Comp, vesselId, out var vessel))
        {
            reason = InvalidVesselMessage;
            return false;
        }

        if (_station.GetOwningStation(ent) is not { } station)
        {
            reason = "shipyard-console-station-not-found";
            return false;
        }

        var currency = ent.Comp.CurrencyStackType;
        var balance = currency is { } stackCurrency ? GetStackCurrencyBalance(station, stackCurrency) : 0;
        TryComp<StationBankAccountComponent>(station, out var bank);
        if (currency == null && (bank == null || !_cargo.TryGetAccount((station, bank), ent.Comp.Account, out balance)))
        {
            reason = "shipyard-console-account-not-found";
            return false;
        }

        if (vessel.Price <= 0)
        {
            reason = InvalidVesselMessage;
            return false;
        }

        var discount = GetDiscountOffer(ent, vessel);
        if (discount?.ReservedBy != null)
        {
            reason = "shipyard-console-discount-reserved";
            return false;
        }

        var price = GetDiscountedPrice(vessel.Price, discount?.Percent ?? 0);
        context = new PurchaseContext(station, bank, currency, vessel, price, discount);
        if (expectedPrice is { } quotedPrice && quotedPrice != price)
        {
            reason = "shipyard-console-price-changed";
            return false;
        }

        if (balance >= price)
            return true;

        reason = currency != null ? "shipyard-console-currency-insufficient" : "shipyard-console-insufficient-funds";
        return false;
    }

    private bool DoPurchase(Entity<ShipyardConsoleComponent> ent, EntityUid user, PurchaseContext context)
    {
        _map.CreateMap(out var stagingMapId);
        var purchaseQueued = false;
        try
        {
            if (context.Discount is { } discount)
                discount.ReservedBy = ent.Owner;

            if (!_mapLoader.TryLoadGrid(stagingMapId, context.Vessel.GridPath, out var shuttleGrid, rot: context.Vessel.Rotation))
            {
                Deny(ent, user, "shipyard-console-load-failed");
                return false;
            }

            var shuttleUid = shuttleGrid.Value.Owner;
            if (!TryGetPurchasedShuttleDestination(shuttleUid, context.Station, ent.Comp.PriorityTag, out _))
            {
                Deny(ent, user, "shipyard-console-docking-failed");
                return false;
            }

            if (!(context.CurrencyStackType is { } currency
                    ? TryAdjustStackCurrencyBalance(context.Station, currency, -context.Price)
                    : TryAdjustBankAccount((context.Station, context.Bank!), ent.Comp.Account, -context.Price)))
            {
                Deny(ent, user, "shipyard-console-transaction-failed");
                return false;
            }

            _pendingPurchases.Add(new PendingShipyardPurchase(
                ent.Owner,
                user,
                context.Station,
                _timing.CurTime + ent.Comp.PurchaseDelay,
                stagingMapId,
                shuttleUid,
                context.Vessel,
                context.Price,
                ent.Comp.Account,
                context.CurrencyStackType,
                GetDiscountPoolKey(ent.Comp),
                context.Discount));
            purchaseQueued = true;
            UpdateDiscountPoolUis(context.Station, GetDiscountPoolKey(ent.Comp));
            UpdateUi(ent);
            return true;
        }
        finally
        {
            if (!purchaseQueued)
            {
                if (context.Discount is { } offer)
                {
                    offer.ReservedBy = null;
                    UpdateDiscountPoolUis(context.Station, GetDiscountPoolKey(ent.Comp));
                }
                DeleteStagingMap(stagingMapId);
            }
        }
    }

    private void UpdatePendingPurchases()
    {
        for (var i = _pendingPurchases.Count - 1; i >= 0; i--)
        {
            var purchase = _pendingPurchases[i];
            if (_timing.CurTime < purchase.CompleteAt)
                continue;

            _pendingPurchases.RemoveAt(i);
            if (!TryComp<ShipyardConsoleComponent>(purchase.Console, out var console))
            {
                RefundPendingPurchase(purchase);
                CleanupPendingPurchase(purchase);
                continue;
            }

            CompletePurchase((purchase.Console, console), purchase);
        }
    }

    private void CompletePurchase(Entity<ShipyardConsoleComponent> ent, PendingShipyardPurchase purchase)
    {
        if (IsConsoleBroken(ent))
        {
            CancelPendingPurchase(ent, purchase, "shipyard-console-broken");
            return;
        }

        if (!_map.MapExists(purchase.StagingMap) || !Exists(purchase.Shuttle))
        {
            CancelPendingPurchase(ent, purchase, "shipyard-console-load-failed");
            return;
        }

        if (_station.GetOwningStation(ent) != purchase.Station ||
            purchase.CurrencyStackType == null && !HasComp<StationBankAccountComponent>(purchase.Station))
        {
            CancelPendingPurchase(ent, purchase, "shipyard-console-station-not-found");
            return;
        }

        if (ent.Comp.CurrencyStackType != purchase.CurrencyStackType)
        {
            CancelPendingPurchase(ent, purchase, "shipyard-console-transaction-failed");
            return;
        }

        if (ent.Comp.CurrentShuttle is { } current && Exists(current))
        {
            CancelPendingPurchase(ent, purchase, "shipyard-console-sell-first");
            return;
        }

        if (!TryGetPurchasedShuttleDestination(
                purchase.Shuttle,
                purchase.Station,
                ent.Comp.PriorityTag,
                out var destination))
        {
            CancelPendingPurchase(ent, purchase, "shipyard-console-docking-failed");
            return;
        }

        try
        {
            if (!TryDeployPurchasedShuttle(purchase.Shuttle, destination))
            {
                CancelPendingPurchase(ent, purchase, "shipyard-console-docking-failed");
                return;
            }
        }
        catch (Exception exception)
        {
            Log.Error(
                "Failed to deploy purchased shuttle {Shuttle} (prototype: {Prototype}): {Exception}",
                ToPrettyString(purchase.Shuttle),
                purchase.Vessel.ID,
                exception);
            CancelPendingPurchase(ent, purchase, "shipyard-console-docking-failed");
            return;
        }

        DeleteStagingMap(purchase.StagingMap);

        if (!Exists(purchase.Shuttle))
        {
            var refunded = RefundPendingPurchase(purchase);
            Deny(
                ent,
                purchase.Actor,
                refunded ? "shipyard-console-docking-failed" : "shipyard-console-refund-failed");
            return;
        }

        _station.AddGridToStation(purchase.Station, purchase.Shuttle);
        ent.Comp.CurrentShuttle = purchase.Shuttle;
        ent.Comp.CurrentShuttlePrice = purchase.Price;
        ent.Comp.InitialShuttleAppraisal = _pricing.AppraiseGrid(purchase.Shuttle);
        ent.Comp.CurrentShuttleVessel = purchase.Vessel;
        Dirty(ent);
        FinishDiscountReservation(purchase, true);

        _adminLogger.Add(
            LogType.StorePurchase,
            LogImpact.Medium,
            $"{ToPrettyString(purchase.Actor):player} purchased shuttle {ToPrettyString(purchase.Shuttle):shuttle} "
            + $"({purchase.Vessel.ID}) for {purchase.Price} {(purchase.CurrencyStackType?.ToString() ?? "credits")} from {purchase.Account} using "
            + $"{ToPrettyString(ent):console}.");
        _audio.PlayPvs(ent.Comp.ConfirmSound, ent);
        if (Exists(purchase.Actor))
            _popup.PopupEntity(Loc.GetString("shipyard-console-purchase-success"), ent, purchase.Actor);
        Announce(ent, ent.Comp.CurrencyStackType != null
                ? "shipyard-console-currency-purchase-announcement" : "shipyard-console-purchase-announcement",
            ("ship", Loc.GetString(purchase.Vessel.Name)), ("cost", purchase.Price),
            ("currency", ent.Comp.CurrencyStackType is { } currencyType ? Loc.GetString(_prototype.Index(currencyType).Name) : string.Empty));
        UpdateUi(ent);
    }

    private void CancelPendingPurchase(
        Entity<ShipyardConsoleComponent> ent,
        PendingShipyardPurchase purchase,
        string message)
    {
        var refunded = RefundPendingPurchase(purchase);
        CleanupPendingPurchase(purchase);
        Deny(
            ent,
            purchase.Actor,
            refunded ? message : "shipyard-console-refund-failed");
    }

    private bool RefundPendingPurchase(PendingShipyardPurchase purchase)
    {
        FinishDiscountReservation(purchase, false);
        var refunded = purchase.CurrencyStackType is { } currency
            ? TryAdjustStackCurrencyBalance(purchase.Station, currency, purchase.Price)
            : TryComp<StationBankAccountComponent>(purchase.Station, out var bank) &&
              TryAdjustBankAccount((purchase.Station, bank), purchase.Account, purchase.Price);
        if (!refunded)
        {
            Log.Error(
                "Failed to refund {Price} for cancelled shipyard purchase {Vessel} at station {Station}",
                purchase.Price,
                purchase.Vessel.ID,
                ToPrettyString(purchase.Station));
            _adminLogger.Add(
                LogType.StoreRefund,
                LogImpact.High,
                $"Failed to refund {purchase.Price} {(purchase.CurrencyStackType?.ToString() ?? "credits")} to {purchase.Account} for cancelled shipyard purchase "
                + $"{purchase.Vessel.ID} by {ToPrettyString(purchase.Actor):player}.");
            return false;
        }

        _adminLogger.Add(
            LogType.StoreRefund,
            LogImpact.Medium,
            $"Refunded {purchase.Price} {(purchase.CurrencyStackType?.ToString() ?? "credits")} to {purchase.Account} for cancelled shipyard purchase "
            + $"{purchase.Vessel.ID} by {ToPrettyString(purchase.Actor):player}.");
        return true;
    }

    private void CleanupPendingPurchase(PendingShipyardPurchase purchase)
    {
        if (Exists(purchase.Shuttle))
            QueueDel(purchase.Shuttle);

        DeleteStagingMap(purchase.StagingMap);
    }

    private void DeleteStagingMap(MapId mapId)
    {
        if (_map.MapExists(mapId))
            _map.DeleteMap(mapId);
    }

    private bool TryGetVessel(
        ShipyardConsoleComponent component,
        ProtoId<ShipyardVesselPrototype> vesselId,
        out ShipyardVesselPrototype vessel)
    {
        vessel = default!;
        if (!_prototype.TryIndex(vesselId, out var candidate))
            return false;

        if (candidate.Group != component.VesselGroup && !component.Vessels.Contains(candidate.ID))
            return false;

        vessel = candidate;
        return true;
    }

    private bool TryGetPurchasedShuttleDestination(
        EntityUid shuttleUid,
        EntityUid stationUid,
        string? priorityTag,
        out PurchasedShuttleDestination destination)
    {
        destination = default;
        if (!HasComp<ShuttleComponent>(shuttleUid) ||
            !TryComp<StationDataComponent>(stationUid, out var stationData))
        {
            return false;
        }

        var bestConfig = string.IsNullOrEmpty(priorityTag)
            ? null
            : GetBestDockingConfig(shuttleUid, stationData, priorityTag, requirePriority: true);
        bestConfig ??= GetBestDockingConfig(shuttleUid, stationData, null, requirePriority: false);

        if (bestConfig != null)
        {
            destination = new PurchasedShuttleDestination(bestConfig, null);
            return true;
        }

        if (!TryGetMainStationGrid(stationUid, shuttleUid, out var mainGrid))
            return false;

        var grid = mainGrid.Owner;
        if (!TryComp(grid, out TransformComponent? gridTransform) ||
            gridTransform.MapUid is not { } mapUid ||
            !mapUid.IsValid())
        {
            return false;
        }

        destination = new PurchasedShuttleDestination(null, grid);
        return true;
    }

    private DockingConfig? GetBestDockingConfig(
        EntityUid shuttleUid,
        StationDataComponent stationData,
        string? priorityTag,
        bool requirePriority)
    {
        DockingConfig? bestConfig = null;
        var purchasedShuttles = GetPurchasedShuttleGrids();
        var shuttleDocks = _docking.GetDocks(shuttleUid);
        foreach (var gridUid in stationData.Grids)
        {
            if (gridUid == shuttleUid || purchasedShuttles.Contains(gridUid) || !Exists(gridUid))
                continue;

            var gridDocks = _docking.GetDocks(gridUid)
                .Where(dock => requirePriority
                    ? TryComp<PriorityDockComponent>(dock, out var priority) && priority.Tag == priorityTag
                    : !HasComp<PriorityDockComponent>(dock))
                .ToList();
            foreach (var config in _docking.GetDockingConfigs(shuttleUid, gridUid, shuttleDocks, gridDocks, priorityTag))
            {
                // Даже дополнительные совпавшие порты не должны занимать чужой приоритетный док.
                if (config.Docks.Any(pair => TryComp<PriorityDockComponent>(pair.DockBUid, out var priority) &&
                                            (!requirePriority || priority.Tag != priorityTag)))
                    continue;

                if (bestConfig == null || config.Docks.Count > bestConfig.Docks.Count)
                {
                    config.TargetGrid = gridUid;
                    bestConfig = config;
                }
            }
        }

        return bestConfig;
    }

    private bool TryDeployPurchasedShuttle(EntityUid shuttleUid, PurchasedShuttleDestination destination)
    {
        if (destination.Config is { } config)
        {
            _shuttle.FTLDock((shuttleUid, Transform(shuttleUid)), config);
            return true;
        }

        return _shuttle.TryFTLProximity(shuttleUid, destination.FallbackGrid!.Value);
    }

    private readonly record struct PurchaseContext(
        EntityUid Station,
        StationBankAccountComponent? Bank,
        ProtoId<StackPrototype>? CurrencyStackType,
        ShipyardVesselPrototype Vessel,
        int Price,
        ShipyardDiscountOffer? Discount);

    private readonly record struct PurchasedShuttleDestination(
        DockingConfig? Config,
        EntityUid? FallbackGrid);

    private readonly record struct PendingShipyardPurchase(
        EntityUid Console,
        EntityUid Actor,
        EntityUid Station,
        TimeSpan CompleteAt,
        MapId StagingMap,
        EntityUid Shuttle,
        ShipyardVesselPrototype Vessel,
        int Price,
        ProtoId<CargoAccountPrototype> Account,
        ProtoId<StackPrototype>? CurrencyStackType,
        ShipyardDiscountPoolKey DiscountPool,
        ShipyardDiscountOffer? Discount);
}
