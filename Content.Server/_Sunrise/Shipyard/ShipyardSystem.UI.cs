using Content.Shared._Sunrise.Shipyard;
using Content.Shared._Sunrise.Shipyard.BUI;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared.Cargo.Components;

namespace Content.Server._Sunrise.Shipyard;

public sealed partial class ShipyardSystem
{
    /*
     * Подготовка состояния интерфейса и обновление банковского счёта.
     */

    private void OnUiOpened(Entity<ShipyardConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateUi(ent);
    }

    private void OnBankBalanceUpdated(Entity<StationBankAccountComponent> ent, ref BankBalanceUpdatedEvent args)
    {
        var query = EntityQueryEnumerator<ShipyardConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (!_ui.IsUiOpen(uid, ShipyardConsoleUiKey.Key) ||
                _station.GetOwningStation(uid) != ent.Owner)
            {
                continue;
            }

            UpdateUi((uid, console));
        }
    }

    private void UpdateUi(Entity<ShipyardConsoleComponent> ent)
    {
        var balance = 0;
        var stationUid = _station.GetOwningStation(ent);
        if (stationUid is { } station)
        {
            if (ent.Comp.CurrencyStackType is { } currency)
                balance = GetStackCurrencyBalance(station, currency);
            else if (TryComp<StationBankAccountComponent>(station, out var bank))
                balance = _cargo.GetBalanceFromAccount((station, bank), ent.Comp.Account);
        }

        var currentSellValue = 0;
        if (ent.Comp.CurrentShuttle is not { } shuttle || !Exists(shuttle))
        {
            if (ent.Comp.CurrentShuttle is not null)
                ClearShuttle(ent);
        }
        else
        {
            currentSellValue = GetCurrentSellValue(ent.Comp, shuttle);
        }

        var vessels = GetAvailableVessels(ent.AsNullable());
        var minimumSellRate = GetSellRate(ent.Comp, ent.Comp.CurrentShuttleVessel);
        var maximumSellRate = minimumSellRate;
        if (ent.Comp.CurrentShuttle == null && vessels.Count > 0)
        {
            minimumSellRate = 1f;
            maximumSellRate = 0f;
            foreach (var vessel in vessels)
            {
                minimumSellRate = Math.Min(minimumSellRate, vessel.SellRate);
                maximumSellRate = Math.Max(maximumSellRate, vessel.SellRate);
            }
        }

        _ui.SetUiState(ent.Owner, ShipyardConsoleUiKey.Key, new ShipyardConsoleInterfaceState(
            ent.Comp.Account,
            balance,
            ent.Comp.CurrencyStackType,
            ent.Comp.AllowCurrencyWithdrawal && ent.Comp.CurrencyStackType != null,
            ent.Comp.CurrentShuttleVessel,
            currentSellValue,
            minimumSellRate,
            maximumSellRate,
            HasPendingAction(ent.Owner),
            vessels));
    }
}
