using System.Diagnostics.CodeAnalysis;
using Content.Shared._Sunrise.Shipyard.BUI;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared._Sunrise.Shipyard.Events;
using Content.Shared.Cargo.Components;
using Content.Shared.DoAfter;
using Content.Shared.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.Server._Sunrise.Shipyard;

public sealed partial class ShipyardSystem
{
    // Удалённая продажа сохраняет обычную очередь верфи и проверку пассажиров перед эвакуацией.
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    private const float EmergencySaleMinimumDistance = 128f;
    private const double EmergencySellRate = 0.15;
    private static readonly TimeSpan EmergencySaleDelay = TimeSpan.FromSeconds(30);

    private void InitializeEmergencyPhone()
    {
        SubscribeLocalEvent<ShipyardEmergencyPhoneComponent, ActivatableUIOpenAttemptEvent>(OnEmergencyPhoneOpenAttempt);
        SubscribeLocalEvent<ShipyardEmergencyPhoneComponent, ShipyardEmergencyCallDoAfterEvent>(OnEmergencyCallFinished);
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
                GetCurrentShuttleName(console), GetEmergencySellValue(console), GetEmergencyCurrencyName(console)));
        }

        if (shuttles.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("shipyard-emergency-phone-no-shuttles"), ent, args.Actor);
            _ui.CloseUi(ent.Owner, ShipyardEmergencyPhoneUiKey.Key);
            return;
        }

        _ui.SetUiState(ent.Owner, ShipyardEmergencyPhoneUiKey.Key, new ShipyardEmergencyPhoneInterfaceState(shuttles));
    }

    private void OnEmergencySell(Entity<ShipyardEmergencyPhoneComponent> ent, ref ShipyardEmergencySellMessage args)
    {
        TryStartEmergencyCall(ent, args.Actor, GetEntity(args.Console), GetEntity(args.Shuttle));
    }

    private bool TryStartEmergencyCall(Entity<ShipyardEmergencyPhoneComponent> ent, EntityUid user, EntityUid consoleUid, EntityUid shuttle)
    {
        if (!CanEmergencySell(ent, user, consoleUid, shuttle, out var reason))
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, user);
            return false;
        }

        return DoStartEmergencyCall(ent, user, consoleUid, shuttle);
    }

    private bool DoStartEmergencyCall(Entity<ShipyardEmergencyPhoneComponent> ent, EntityUid user, EntityUid consoleUid, EntityUid shuttle)
    {
        var args = new DoAfterArgs(EntityManager, user, ent.Comp.CallDuration,
            new ShipyardEmergencyCallDoAfterEvent { Console = GetNetEntity(consoleUid), Shuttle = GetNetEntity(shuttle) }, ent.Owner, used: ent.Owner)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
            CancelDuplicate = false,
        };
        return _doAfter.TryStartDoAfter(args);
    }

    private void OnEmergencyCallFinished(Entity<ShipyardEmergencyPhoneComponent> ent, ref ShipyardEmergencyCallDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        TryQueueEmergencySale(ent, args.User, GetEntity(args.Console), GetEntity(args.Shuttle));
    }

    private bool TryQueueEmergencySale(Entity<ShipyardEmergencyPhoneComponent> ent, EntityUid user, EntityUid consoleUid, EntityUid shuttle)
    {
        if (!CanEmergencySell(ent, user, consoleUid, shuttle, out var reason))
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, user);
            return false;
        }

        DoQueueEmergencySale((consoleUid, Comp<ShipyardConsoleComponent>(consoleUid)), user, shuttle);
        return true;
    }

    private void DoQueueEmergencySale(Entity<ShipyardConsoleComponent> ent, EntityUid user, EntityUid shuttle)
    {
        var name = GetCurrentShuttleName(ent.Comp);
        _pendingActions.Add(new PendingShipyardAction(ent.Owner, user, _timing.CurTime + EmergencySaleDelay,
            name, shuttle, _station.GetOwningStation(ent)!.Value, Emergency: true));
        Announce(ent, "shipyard-emergency-phone-called", ("ship", name), ("delay", EmergencySaleDelay.TotalSeconds),
            ("refund", GetEmergencySellValue(ent.Comp)), ("currency", GetEmergencyCurrencyName(ent.Comp)));
        _popup.PopupEntity(Loc.GetString("shipyard-emergency-phone-call-success"), user, user);
        UpdateUi(ent);
    }

    private bool CanUseEmergencyPhone(Entity<ShipyardEmergencyPhoneComponent> ent, EntityUid user,
        [NotNullWhen(false)] out string? reason)
    {
        reason = null;
        if (!Exists(user) || _hands.GetActiveItem(user) != ent.Owner)
        {
            reason = "shipyard-emergency-phone-hold";
            return false;
        }

        if (!_access.IsAllowed(user, ent))
        {
            reason = "shipyard-console-access-denied";
            return false;
        }

        if (_station.GetOwningStation(user) == null)
        {
            reason = "shipyard-emergency-phone-no-station";
            return false;
        }

        return true;
    }

    private bool CanEmergencySell(Entity<ShipyardEmergencyPhoneComponent> phone, EntityUid user,
        EntityUid consoleUid, EntityUid shuttle, [NotNullWhen(false)] out string? reason)
    {
        if (!CanUseEmergencyPhone(phone, user, out reason))
            return false;

        if (!TryComp<ShipyardConsoleComponent>(consoleUid, out var console) ||
            console.VesselGroup != phone.Comp.VesselGroup ||
            _station.GetOwningStation(user) is not { } station || _station.GetOwningStation(consoleUid) != station)
        {
            reason = "shipyard-emergency-phone-wrong-shipyard";
            return false;
        }

        if (console.CurrentShuttle != shuttle || !Exists(shuttle))
        {
            reason = "shipyard-console-no-shuttle";
            return false;
        }

        if (HasPendingAction(consoleUid))
        {
            reason = "shipyard-console-action-pending";
            return false;
        }

        if (!IsShuttleInEmergencyRange(shuttle, station))
        {
            reason = "shipyard-emergency-phone-invalid-position";
            return false;
        }

        if (GetShuttleOccupantCount(shuttle) > 0)
        {
            reason = "shipyard-emergency-phone-occupied";
            return false;
        }

        if (console.CurrencyStackType == null &&
            (!TryComp<StationBankAccountComponent>(station, out var bank) ||
             !_cargo.TryGetAccount((station, bank), console.Account, out _)))
        {
            reason = "shipyard-console-account-not-found";
            return false;
        }

        return true;
    }

    private bool IsShuttleInEmergencyRange(EntityUid shuttle, EntityUid station)
    {
        // Расстояние измеряется от главного грида станции, а не от других купленных шаттлов.
        return _station.GetLargestGrid(station) is { } grid && grid != shuttle &&
               Transform(grid).MapID == Transform(shuttle).MapID &&
               (_transform.GetWorldPosition(grid) - _transform.GetWorldPosition(shuttle)).LengthSquared()
               > EmergencySaleMinimumDistance * EmergencySaleMinimumDistance;
    }

    private static int GetEmergencySellValue(ShipyardConsoleComponent console)
    {
        return (int) Math.Round(Math.Max(0, console.CurrentShuttlePrice) * EmergencySellRate);
    }

    private string GetEmergencyCurrencyName(ShipyardConsoleComponent console)
    {
        return console.CurrencyStackType is { } currency
            ? Loc.GetString(_prototype.Index(currency).Name)
            : Loc.GetString("shipyard-emergency-phone-credits");
    }
}
