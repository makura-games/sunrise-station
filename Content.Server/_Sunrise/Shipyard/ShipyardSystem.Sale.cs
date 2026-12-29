using System.Diagnostics.CodeAnalysis;

using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared._Sunrise.Shipyard.Events;
using Content.Shared._Sunrise.Shipyard.Prototypes;
using Content.Shared.Administration.Logs;
using Content.Shared.Cargo.Components;
using Content.Shared.Database;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind.Components;
using Content.Shared.SSDIndicator;
using Content.Shared.Station.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Shipyard;

public sealed partial class ShipyardSystem
{
    /*
     * Delayed sale validation and shuttle appraisal logic.
     */

    private void OnSell(Entity<ShipyardConsoleComponent> ent, ref ShipyardConsoleSellMessage args)
    {
        if (!args.Actor.IsValid())
            return;

        TrySell(ent.AsNullable(), args.Actor);
    }

    /// <summary>
    /// Attempts to queue the shuttle linked to a shipyard console for sale.
    /// </summary>
    public bool TrySell(Entity<ShipyardConsoleComponent?> ent, EntityUid user)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        Entity<ShipyardConsoleComponent> resolved = (ent.Owner, ent.Comp);
        if (!CanSell(ent, user, out var reason))
        {
            DenySell(resolved, user, reason);

            return false;
        }

        DoSell(resolved, user);
        return true;
    }

    /// <summary>
    /// Checks whether the user can queue the shuttle linked to a shipyard console for sale.
    /// </summary>
    public bool CanSell(
        Entity<ShipyardConsoleComponent?> ent,
        EntityUid user,
        [NotNullWhen(false)] out string? reason)
    {
        reason = null;

        if (!Resolve(ent, ref ent.Comp, false))
        {
            reason = "shipyard-console-unavailable";
            return false;
        }

        if (!Exists(user) || !_interaction.InRangeAndAccessible((user, null), (ent.Owner, null)))
        {
            reason = "interaction-system-user-interaction-cannot-reach";
            return false;
        }

        if (!_access.IsAllowed(user, ent))
        {
            reason = "shipyard-console-access-denied";
            return false;
        }

        if (IsConsoleBroken(ent))
        {
            reason = "shipyard-console-broken";
            return false;
        }

        if (HasPendingAction(ent.Owner))
        {
            reason = "shipyard-console-action-pending";
            return false;
        }

        if (ent.Comp.CurrentShuttle is not { } shuttleUid || !Exists(shuttleUid))
        {
            reason = "shipyard-console-no-shuttle";
            return false;
        }

        var stationUid = _station.GetOwningStation(ent);
        if (stationUid is not { } station)
        {
            reason = "shipyard-console-station-not-found";
            return false;
        }

        if (!IsShuttleNearStation(shuttleUid, station, ent.Comp.MaxSellDistance))
        {
            reason = "shipyard-console-shuttle-too-far";
            return false;
        }

        var occupantCount = GetShuttleOccupantCount(shuttleUid);
        if (occupantCount > 0)
        {
            reason = "shipyard-console-shuttle-occupied";
            return false;
        }

        if (ent.Comp.CurrencyStackType == null &&
            (!TryComp<StationBankAccountComponent>(station, out var bank) ||
             !_cargo.TryGetAccount((station, bank), ent.Comp.Account, out _)))
        {
            reason = "shipyard-console-account-not-found";
            return false;
        }

        return true;
    }

    private void DoSell(Entity<ShipyardConsoleComponent> ent, EntityUid user)
    {
        var soldName = GetCurrentShuttleName(ent.Comp);
        _pendingActions.Add(new PendingShipyardAction(
            ent.Owner,
            user,
            _timing.CurTime + ent.Comp.SaleDelay,
            soldName,
            ent.Comp.CurrentShuttle!.Value,
            _station.GetOwningStation(ent)!.Value));
        _audio.PlayPvs(ent.Comp.ConfirmSound, ent);
        _popup.PopupEntity(Loc.GetString("shipyard-console-sale-queued",
            ("delay", ent.Comp.SaleDelay.TotalSeconds), ("ship", soldName)), ent, user);
        Announce(ent, "shipyard-console-sale-queued-announcement",
            ("ship", soldName), ("delay", ent.Comp.SaleDelay.TotalSeconds));
        UpdateUi(ent);
    }

    private void DenySell(Entity<ShipyardConsoleComponent> ent, EntityUid user, string reason)
    {
        if (reason == "shipyard-console-shuttle-too-far")
        {
            Deny(ent, user, reason, ("distance", ent.Comp.MaxSellDistance));
            return;
        }

        if (reason == "shipyard-console-shuttle-occupied" &&
            ent.Comp.CurrentShuttle is { } shuttleUid &&
            Exists(shuttleUid))
        {
            Deny(ent, user, reason, ("count", GetShuttleOccupantCount(shuttleUid)));
            return;
        }

        Deny(ent, user, reason);
    }

    private void CompleteSale(Entity<ShipyardConsoleComponent> ent, PendingShipyardAction action)
    {
        if (!action.Emergency && IsConsoleBroken(ent))
        {
            CancelAction(ent, action, "shipyard-console-broken");
            return;
        }

        if (ent.Comp.CurrentShuttle is not { } shuttleUid || !Exists(shuttleUid))
        {
            ClearShuttle(ent);
            CancelAction(ent, action, "shipyard-console-no-shuttle");
            return;
        }

        if (shuttleUid != action.Shuttle)
        {
            CancelAction(ent, action, "shipyard-console-no-shuttle");
            return;
        }

        var stationUid = _station.GetOwningStation(ent);
        if (stationUid is not { } station || station != action.Station)
        {
            CancelAction(ent, action, "shipyard-console-station-not-found");
            return;
        }

        if (action.Emergency && !IsShuttleInEmergencyRange(shuttleUid, station))
        {
            CancelAction(ent, action, "shipyard-emergency-phone-invalid-position");
            return;
        }

        if (!action.Emergency && !IsShuttleNearStation(shuttleUid, station, ent.Comp.MaxSellDistance))
        {
            CancelAction(ent, action, "shipyard-console-shuttle-too-far", ("distance", ent.Comp.MaxSellDistance));
            return;
        }

        var occupantCount = GetShuttleOccupantCount(shuttleUid);
        if (occupantCount > 0)
        {
            CancelAction(ent, action, "shipyard-console-shuttle-occupied", ("count", occupantCount));
            return;
        }

        var refund = action.Emergency ? GetEmergencySellValue(ent.Comp) : GetCurrentSellValue(ent.Comp, shuttleUid);
        if (!(ent.Comp.CurrencyStackType is { } currency
                ? TryAdjustStackCurrencyBalance(station, currency, refund)
                : TryComp<StationBankAccountComponent>(station, out var bank) &&
                  TryAdjustBankAccount((station, bank), ent.Comp.Account, refund)))
        {
            CancelAction(ent, action, "shipyard-console-transaction-failed");
            return;
        }

        _adminLogger.Add(
            LogType.StoreRefund,
            LogImpact.Medium,
            $"{ToPrettyString(action.Actor):player} sold shuttle {ToPrettyString(shuttleUid):shuttle} "
            + $"for {refund} {(ent.Comp.CurrencyStackType != null ? "stack currency" : "credits")} to {ent.Comp.Account} using {ToPrettyString(ent):console} (emergency: {action.Emergency}).");
        QueueDel(shuttleUid);
        ClearShuttle(ent);
        _audio.PlayPvs(ent.Comp.ConfirmSound, ent);
        PopupActionActor(ent, action, "shipyard-console-sell-success");
        Announce(ent, ent.Comp.CurrencyStackType != null
                ? "shipyard-console-currency-sale-announcement" : "shipyard-console-sale-announcement",
            ("ship", action.ShipName!), ("refund", refund),
            ("currency", ent.Comp.CurrencyStackType is { } currencyType ? Loc.GetString(_prototype.Index(currencyType).Name) : string.Empty));
        UpdateUi(ent);
    }

    private bool HasPendingAction(EntityUid console)
    {
        foreach (var purchase in _pendingPurchases)
        {
            if (purchase.Console == console)
                return true;
        }

        foreach (var action in _pendingActions)
        {
            if (action.Console == console)
                return true;
        }

        return false;
    }

    private void CancelAction(
        Entity<ShipyardConsoleComponent> ent,
        PendingShipyardAction action,
        string message,
        params (string Key, object Value)[] args)
    {
        _audio.PlayPvs(ent.Comp.ErrorSound, ent);
        PopupActionActor(ent, action, message, args);
        Announce(ent, "shipyard-console-sale-cancelled-announcement",
            ("ship", action.ShipName ?? Loc.GetString("shipyard-console-unknown-shuttle")),
            ("reason", Loc.GetString(message, args)));
        UpdateUi(ent);
    }

    private void PopupActionActor(
        Entity<ShipyardConsoleComponent> ent,
        PendingShipyardAction action,
        string message,
        params (string Key, object Value)[] args)
    {
        if (Exists(action.Actor))
            _popup.PopupEntity(Loc.GetString(message, args), ent, action.Actor);
    }

    private bool IsShuttleNearStation(EntityUid shuttleUid, EntityUid stationUid, float maxDistance)
    {
        if (!TryComp<StationDataComponent>(stationUid, out var stationData))
            return false;

        var shuttleTransform = Transform(shuttleUid);
        var shuttlePosition = _transform.GetWorldPosition(shuttleUid);
        var maxDistanceSquared = maxDistance * maxDistance;
        foreach (var gridUid in stationData.Grids)
        {
            if (gridUid == shuttleUid || !Exists(gridUid))
                continue;

            var gridTransform = Transform(gridUid);
            if (gridTransform.MapID != shuttleTransform.MapID)
                continue;

            if ((_transform.GetWorldPosition(gridUid) - shuttlePosition).LengthSquared() <= maxDistanceSquared)
                return true;
        }

        return false;
    }

    private int GetShuttleOccupantCount(EntityUid shuttleUid)
    {
        var occupants = new HashSet<EntityUid>();
        var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (HasComp<GhostComponent>(uid))
                continue;

            if (IsEntityOnShuttle(uid, shuttleUid, xform))
                occupants.Add(uid);
        }

        var ssdQuery = EntityQueryEnumerator<SSDIndicatorComponent, MindContainerComponent, TransformComponent>();
        while (ssdQuery.MoveNext(out var uid, out var ssd, out var mind, out var xform))
        {
            if (HasComp<GhostComponent>(uid))
                continue;

            var hasMind = mind.HasMind;
            if (!hasMind && mind.LastMindStored is { } lastMind)
                hasMind = Exists(lastMind);

            if (!ssd.IsSSD || !hasMind)
                continue;

            if (IsEntityOnShuttle(uid, shuttleUid, xform))
                occupants.Add(uid);
        }

        return occupants.Count;
    }

    private bool IsEntityOnShuttle(EntityUid uid, EntityUid shuttleUid, TransformComponent? xform = null)
    {
        if (!Resolve(uid, ref xform, false))
            return false;

        if (xform.GridUid == shuttleUid || xform.ParentUid == shuttleUid)
            return true;

        var parent = xform.ParentUid;
        while (parent.IsValid())
        {
            if (parent == shuttleUid)
                return true;

            if (!TryComp(parent, out TransformComponent? parentXform))
                return false;

            if (parentXform.GridUid == shuttleUid)
                return true;

            parent = parentXform.ParentUid;
        }

        return false;
    }

    private void ClearShuttle(Entity<ShipyardConsoleComponent> ent)
    {
        ent.Comp.CurrentShuttle = null;
        ent.Comp.CurrentShuttlePrice = 0;
        ent.Comp.InitialShuttleAppraisal = 0;
        ent.Comp.CurrentShuttleVessel = null;
        Dirty(ent);
    }

    private string GetCurrentShuttleName(ShipyardConsoleComponent component)
    {
        return component.CurrentShuttleVessel is { } vesselId &&
               _prototype.TryIndex(vesselId, out ShipyardVesselPrototype? vessel)
            ? Loc.GetString(vessel.Name)
            : Loc.GetString("shipyard-console-unknown-shuttle");
    }

    // The refund is reduced proportionally to how much the vessel's valuation has decreased
    // relative to the valuation at the time of purchase (for example, due to equipment removal).
    private int GetCurrentSellValue(ShipyardConsoleComponent component, EntityUid shuttleUid)
    {
        var sellRate = GetSellRate(component, component.CurrentShuttleVessel);
        var maximumRefund = component.CurrentShuttlePrice * (double) sellRate;
        if (component.InitialShuttleAppraisal <= 0)
            return (int) Math.Round(maximumRefund);

        var currentAppraisal = Math.Max(0, _pricing.AppraiseGrid(shuttleUid));
        var retainedValue = Math.Clamp(currentAppraisal / component.InitialShuttleAppraisal, 0d, 1d);
        return (int) Math.Round(maximumRefund * retainedValue);
    }

    private float GetSellRate(ShipyardConsoleComponent component, ProtoId<ShipyardVesselPrototype>? vesselId)
    {
        var sellRate = component.SellRate;
        if (vesselId is { } id && _prototype.TryIndex(id, out ShipyardVesselPrototype? vessel) &&
            vessel.SellRate is { } vesselSellRate)
        {
            sellRate = vesselSellRate;
        }

        return float.IsFinite(sellRate) ? Math.Clamp(sellRate, 0f, 1f) : 0f;
    }

    private readonly record struct PendingShipyardAction(
        EntityUid Console,
        EntityUid Actor,
        TimeSpan CompleteAt,
        string? ShipName,
        EntityUid Shuttle,
        EntityUid Station,
        bool Emergency = false);
}
