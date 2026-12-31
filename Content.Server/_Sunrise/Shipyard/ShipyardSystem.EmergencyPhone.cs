using System.Diagnostics.CodeAnalysis;
using Content.Shared._Sunrise.Shipyard.BUI;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared._Sunrise.Shipyard.Events;
using Content.Shared.ActionBlocker;
using Content.Shared.Cargo.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.UserInterface;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Shipyard;

public sealed partial class ShipyardSystem
{
    // Разговор с диспетчером использует стандартный DoAfter; после него запускается очередь продажи.
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    private static readonly EntProtoId PhoneCallEffect = "SunriseShipyardPhoneCallEffect";

    private void InitializeEmergencyPhone()
    {
        SubscribeLocalEvent<ShipyardEmergencyPhoneComponent, ActivatableUIOpenAttemptEvent>(OnEmergencyPhoneOpenAttempt);
        SubscribeLocalEvent<ShipyardEmergencyPhoneComponent, ExaminedEvent>(OnEmergencyPhoneExamined);
        SubscribeLocalEvent<ShipyardEmergencyCallDoAfterEvent>(OnEmergencyCallDoAfter);
        Subs.BuiEvents<ShipyardEmergencyPhoneComponent>(ShipyardEmergencyPhoneUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnEmergencyPhoneOpened);
            subs.Event<ShipyardEmergencySellMessage>(OnEmergencySell);
        });
    }

    private void OnEmergencyPhoneOpenAttempt(Entity<ShipyardEmergencyPhoneComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (CanUseEmergencyPhone(ent, args.User, out var reason))
            return;

        args.Cancel();
        if (!args.Silent)
            _popup.PopupEntity(Loc.GetString(reason), ent, args.User);
    }

    private void OnEmergencyPhoneExamined(Entity<ShipyardEmergencyPhoneComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("shipyard-emergency-phone-terms", ("distance", ent.Comp.MinimumDistance),
            ("percent", GetEmergencyRefundPercent(ent.Comp)), ("delay", ent.Comp.SaleDelay.TotalSeconds)));
    }

    private void OnEmergencyCallDoAfter(ShipyardEmergencyCallDoAfterEvent args)
    {
        var effect = GetEntity(args.Effect);
        if (Exists(effect))
            QueueDel(effect);

        if (args.Used is { } phone && TryComp<ShipyardEmergencyPhoneComponent>(phone, out var component))
        {
            component.Caller = null;
            if (!args.Cancelled)
                TryQueueEmergencySale((phone, component), args.User, GetEntity(args.Console), GetEntity(args.Shuttle));
        }

        if (args.Cancelled && Exists(args.User))
            _popup.PopupEntity(Loc.GetString("shipyard-emergency-phone-call-cancelled"), args.User, args.User);
    }

    private void OnEmergencyPhoneOpened(Entity<ShipyardEmergencyPhoneComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!CanUseEmergencyPhone(ent, args.Actor, out _))
            return;

        var station = _station.GetOwningStation(args.Actor);
        var shuttles = new List<ShipyardEmergencyShuttle>();
        var query = EntityQueryEnumerator<ShipyardConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (console.VesselGroup != ent.Comp.VesselGroup || _station.GetOwningStation(uid) != station ||
                console.CurrentShuttle is not { } shuttle || !Exists(shuttle) || HasPendingAction(uid))
                continue;

            shuttles.Add(new ShipyardEmergencyShuttle(GetNetEntity(uid), GetNetEntity(shuttle),
                GetCurrentShuttleName(console), GetEmergencySellValue(console, ent.Comp), GetEmergencyCurrencyName(console)));
        }

        if (shuttles.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("shipyard-emergency-phone-no-shuttles"), ent, args.Actor);
            _ui.CloseUi(ent.Owner, ShipyardEmergencyPhoneUiKey.Key);
            return;
        }
        _ui.SetUiState(ent.Owner, ShipyardEmergencyPhoneUiKey.Key,
            new ShipyardEmergencyPhoneInterfaceState(shuttles, GetEmergencyRefundPercent(ent.Comp)));
    }

    private void OnEmergencySell(Entity<ShipyardEmergencyPhoneComponent> ent, ref ShipyardEmergencySellMessage args)
    {
        if (args.Actor.IsValid())
            TryStartEmergencyCall(ent, args.Actor, GetEntity(args.Console), GetEntity(args.Shuttle));
    }

    private bool TryStartEmergencyCall(Entity<ShipyardEmergencyPhoneComponent> ent, EntityUid user, EntityUid consoleUid, EntityUid shuttle)
    {
        if (!CanEmergencySell(ent, user, consoleUid, shuttle, out var reason))
        {
            _popup.PopupEntity(Loc.GetString(reason, ("distance", ent.Comp.MinimumDistance)), ent, user);
            return false;
        }

        if (ent.Comp.Caller != null)
        {
            _popup.PopupEntity(Loc.GetString("shipyard-console-action-pending"), ent, user);
            return false;
        }
        return DoStartEmergencyCall(ent, user, consoleUid, shuttle);
    }

    private bool DoStartEmergencyCall(Entity<ShipyardEmergencyPhoneComponent> ent, EntityUid user, EntityUid consoleUid, EntityUid shuttle)
    {
        var effect = Spawn(PhoneCallEffect, new EntityCoordinates(user, 0, 0));
        var args = new DoAfterArgs(EntityManager, user, ent.Comp.CallDuration,
            new ShipyardEmergencyCallDoAfterEvent(GetNetEntity(consoleUid), GetNetEntity(shuttle), GetNetEntity(effect)),
            null, used: ent.Owner)
        {
            Broadcast = true,
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
            DuplicateCondition = DuplicateConditions.SameEvent,
            CancelDuplicate = false,
        };
        if (!_doAfter.TryStartDoAfter(args))
        {
            QueueDel(effect);
            return false;
        }

        ent.Comp.Caller = user;
        return true;
    }

    private bool TryQueueEmergencySale(Entity<ShipyardEmergencyPhoneComponent> ent, EntityUid user, EntityUid consoleUid, EntityUid shuttle)
    {
        if (!CanEmergencySell(ent, user, consoleUid, shuttle, out var reason))
        {
            _popup.PopupEntity(Loc.GetString(reason, ("distance", ent.Comp.MinimumDistance)), ent, user);
            return false;
        }
        DoQueueEmergencySale((consoleUid, Comp<ShipyardConsoleComponent>(consoleUid)), ent.Comp, user, shuttle);
        return true;
    }

    private void DoQueueEmergencySale(Entity<ShipyardConsoleComponent> ent, ShipyardEmergencyPhoneComponent phone, EntityUid user, EntityUid shuttle)
    {
        var name = GetCurrentShuttleName(ent.Comp);
        var refund = GetEmergencySellValue(ent.Comp, phone);
        _pendingActions.Add(new PendingShipyardAction(ent.Owner, user, _timing.CurTime + phone.SaleDelay,
            name, shuttle, _station.GetOwningStation(ent)!.Value, Emergency: true, MinimumDistance: phone.MinimumDistance, Refund: refund));
        Announce(ent, "shipyard-emergency-phone-called", ("ship", name), ("delay", phone.SaleDelay.TotalSeconds),
            ("refund", refund), ("currency", GetEmergencyCurrencyName(ent.Comp)), ("percent", GetEmergencyRefundPercent(phone)));
        _popup.PopupEntity(Loc.GetString("shipyard-emergency-phone-call-success", ("delay", phone.SaleDelay.TotalSeconds)), user, user);
        UpdateUi(ent);
    }

    private bool CanUseEmergencyPhone(Entity<ShipyardEmergencyPhoneComponent> ent, EntityUid user,
        [NotNullWhen(false)] out string? reason)
    {
        reason = null;
        if (!Exists(user) || _hands.GetActiveItem(user) != ent.Owner || !_actionBlocker.CanInteract(user, null))
            reason = "shipyard-emergency-phone-hold";
        else if (!_access.IsAllowed(user, ent))
            reason = "shipyard-emergency-phone-access-denied";
        else if (_station.GetOwningStation(user) == null)
            reason = "shipyard-emergency-phone-no-station";
        return reason == null;
    }

    private bool CanEmergencySell(Entity<ShipyardEmergencyPhoneComponent> phone, EntityUid user,
        EntityUid consoleUid, EntityUid shuttle, [NotNullWhen(false)] out string? reason)
    {
        if (!CanUseEmergencyPhone(phone, user, out reason))
            return false;

        if (!TryComp<ShipyardConsoleComponent>(consoleUid, out var console) ||
            console.VesselGroup != phone.Comp.VesselGroup ||
            _station.GetOwningStation(user) is not { } station || _station.GetOwningStation(consoleUid) != station)
            reason = "shipyard-emergency-phone-wrong-shipyard";
        else if (console.CurrentShuttle != shuttle || !Exists(shuttle))
            reason = "shipyard-console-no-shuttle";
        else if (HasPendingAction(consoleUid))
            reason = "shipyard-console-action-pending";
        else if (!IsShuttleInEmergencyRange(shuttle, station, phone.Comp.MinimumDistance))
            reason = "shipyard-emergency-phone-invalid-position";
        else if (GetShuttleOccupantCount(shuttle) > 0)
            reason = "shipyard-emergency-phone-occupied";
        else if (console.CurrencyStackType == null &&
                 (!TryComp<StationBankAccountComponent>(station, out var bank) ||
                  !_cargo.TryGetAccount((station, bank), console.Account, out _)))
            reason = "shipyard-console-account-not-found";
        return reason == null;
    }

    private bool IsShuttleInEmergencyRange(EntityUid shuttle, EntityUid station, float minimumDistance)
    {
        return TryGetShuttleStationDistance(shuttle, station, out var distance) && distance > minimumDistance;
    }

    private static int GetEmergencySellValue(ShipyardConsoleComponent console, ShipyardEmergencyPhoneComponent phone)
    {
        return (int) Math.Round(Math.Max(0, console.CurrentShuttlePrice) * (double) Math.Clamp(phone.SellRate, 0f, 1f));
    }

    private static int GetEmergencyRefundPercent(ShipyardEmergencyPhoneComponent phone)
    {
        return (int) Math.Round(Math.Clamp(phone.SellRate, 0f, 1f) * 100);
    }

    private string GetEmergencyCurrencyName(ShipyardConsoleComponent console)
    {
        return console.CurrencyStackType is { } currency
            ? Loc.GetString(_prototype.Index(currency).Name)
            : Loc.GetString("shipyard-emergency-phone-credits");
    }

}
