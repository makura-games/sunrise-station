using System.Diagnostics.CodeAnalysis;
using Content.Shared._Sunrise.Shipyard;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Shipyard;

public sealed partial class ShipyardSystem
{
    // Операции с отдельными балансами стековых валют станции.

    private int GetStackCurrencyBalance(EntityUid station, ProtoId<StackPrototype> currency)
    {
        return TryComp<ShipyardCurrencyAccountComponent>(station, out var account)
            ? account.Balances.GetValueOrDefault(currency)
            : 0;
    }

    private bool TryAdjustStackCurrencyBalance(EntityUid station, ProtoId<StackPrototype> currency, int amount)
    {
        if (!Exists(station))
            return false;

        var balance = (long) GetStackCurrencyBalance(station, currency) + amount;
        if (balance is < 0 or > int.MaxValue)
            return false;

        var account = EnsureComp<ShipyardCurrencyAccountComponent>(station);
        account.Balances[currency] = (int) balance;
        var query = EntityQueryEnumerator<ShipyardConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (console.CurrencyStackType == currency && _ui.IsUiOpen(uid, ShipyardConsoleUiKey.Key) &&
                _station.GetOwningStation(uid) == station)
                UpdateUi((uid, console));
        }

        return true;
    }

    /// <summary>
    /// Проверяет доступность консоли, тип валюты и свободное место на соответствующем счёте.
    /// </summary>
    public bool CanDepositStackCurrency(Entity<ShipyardConsoleComponent?> ent, EntityUid currencyStack, EntityUid user)
    {
        return CanDepositStackCurrency(ent, currencyStack, user, out _);
    }

    private bool CanDepositStackCurrency(Entity<ShipyardConsoleComponent?> ent, EntityUid currencyStack, EntityUid user,
        [NotNullWhen(false)] out string? reason)
    {
        reason = null;
        if (!Resolve(ent, ref ent.Comp, false))
            reason = "shipyard-console-unavailable";
        else if (!Exists(user) || !_interaction.InRangeAndAccessible((user, null), (ent.Owner, null)))
            reason = "interaction-system-user-interaction-cannot-reach";
        else if (!_access.IsAllowed(user, ent))
            reason = "shipyard-console-access-denied";
        else if (IsConsoleBroken(ent))
            reason = "shipyard-console-broken";

        if (reason != null)
            return false;

        if (ent.Comp!.CurrencyStackType is not { } currency ||
            !TryComp<StackComponent>(currencyStack, out var stack) || stack.StackTypeId != currency || stack.Unlimited)
        {
            reason = "shipyard-console-invalid-currency";
            return false;
        }

        if (_station.GetOwningStation(ent) is not { } station)
        {
            reason = "shipyard-console-station-not-found";
            return false;
        }

        var amount = _stack.GetCount((currencyStack, stack));
        if (amount <= 0)
            reason = "shipyard-console-invalid-currency";
        else if ((long) GetStackCurrencyBalance(station, currency) + amount > int.MaxValue)
            reason = "shipyard-console-account-limit-reached";
        return reason == null;
    }

    /// <summary>
    /// Вносит всю стопку разрешённой валюты на отдельный счёт верфи станции.
    /// </summary>
    public bool TryDepositStackCurrency(Entity<ShipyardConsoleComponent?> ent, EntityUid currencyStack, EntityUid user)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        Entity<ShipyardConsoleComponent> console = (ent.Owner, ent.Comp);
        if (!CanDepositStackCurrency(ent, currencyStack, user, out var reason))
        {
            Deny(console, user, reason);
            return false;
        }

        if (DoDepositStackCurrency(console, currencyStack, user))
            return true;

        Deny(console, user, "shipyard-console-transaction-failed");
        return false;
    }

    private bool DoDepositStackCurrency(Entity<ShipyardConsoleComponent> ent, EntityUid currencyStack, EntityUid user)
    {
        if (ent.Comp.CurrencyStackType is not { } currency ||
            !TryComp<StackComponent>(currencyStack, out var stack) ||
            _station.GetOwningStation(ent) is not { } station)
            return false;

        var amount = _stack.GetCount((currencyStack, stack));
        if (amount <= 0 || !TryAdjustStackCurrencyBalance(station, currency, amount))
            return false;

        // Обнуляем стопку до отложенного удаления, чтобы повторное взаимодействие не зачислило её ещё раз.
        _stack.SetCount((currencyStack, stack), 0);
        var currencyName = Loc.GetString(_prototype.Index(currency).Name);
        _adminLogger.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(user):player} deposited {amount} {currency} into {ToPrettyString(ent):console}.");
        _audio.PlayPvs(ent.Comp.ConfirmSound, ent);
        _popup.PopupEntity(Loc.GetString("shipyard-console-currency-deposit",
            ("amount", amount), ("currency", currencyName)), ent, user);
        return true;
    }

}
