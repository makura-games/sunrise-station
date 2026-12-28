using Content.Shared._Sunrise.Shipyard;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Shipyard;

public sealed partial class ShipyardSystem
{
    // Расчёт стоимости и операции с отдельными балансами стековых валют станции.

    /// <summary>
    /// Возвращает округлённую вверх стоимость либо ноль при некорректном множителе или переполнении.
    /// </summary>
    private static int GetPurchasePrice(ShipyardConsoleComponent console, int price)
    {
        if (console.CurrencyStackType == null)
            return price;

        var result = Math.Ceiling(price * console.CurrencyPriceMultiplier);
        return double.IsFinite(result) && result is > 0 and <= int.MaxValue ? (int) result : 0;
    }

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
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.CurrencyStackType is not { } currency ||
            !TryComp<StackComponent>(currencyStack, out var stack) || stack.StackTypeId != currency || stack.Unlimited)
            return false;

        if (!Exists(user) || !_interaction.InRangeAndAccessible((user, null), (ent.Owner, null)) ||
            !_access.IsAllowed(user, ent) || IsConsoleBroken(ent) ||
            _station.GetOwningStation(ent) is not { } station)
            return false;

        var amount = _stack.GetCount((currencyStack, stack));
        return amount > 0 && (long) GetStackCurrencyBalance(station, currency) + amount <= int.MaxValue;
    }

    /// <summary>
    /// Вносит всю стопку разрешённой валюты на отдельный счёт верфи станции.
    /// </summary>
    public bool TryDepositStackCurrency(Entity<ShipyardConsoleComponent?> ent, EntityUid currencyStack, EntityUid user)
    {
        if (!CanDepositStackCurrency(ent, currencyStack, user) || !Resolve(ent, ref ent.Comp, false))
            return false;

        return DoDepositStackCurrency((ent.Owner, ent.Comp), currencyStack, user);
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

    /// <summary>
    /// Сохраняет прежний вызов внесения утильских тикетов для существующих пользователей API.
    /// </summary>
    public bool TryDepositTicket(Entity<ShipyardConsoleComponent?> ent, EntityUid ticket, EntityUid user)
    {
        return Resolve(ent, ref ent.Comp, false) && ent.Comp.UseTickets &&
               TryDepositStackCurrency(ent, ticket, user);
    }
}
