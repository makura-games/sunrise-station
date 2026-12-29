using System.Diagnostics.CodeAnalysis;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared._Sunrise.Shipyard.Events;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Stacks;

namespace Content.Server._Sunrise.Shipyard;

public sealed partial class ShipyardSystem
{
    // Выдача разрешённой прототипом стековой валюты из общего счёта станции.
    [Dependency] private SharedHandsSystem _hands = default!;

    private void OnWithdraw(Entity<ShipyardConsoleComponent> ent, ref ShipyardConsoleWithdrawMessage args)
    {
        if (!args.Actor.IsValid())
            return;

        TryWithdrawStackCurrency(ent.AsNullable(), args.Actor);
    }

    /// <summary>
    /// Выдаёт доступный остаток валюты в пределах одной стопки в руки или рядом с консолью.
    /// </summary>
    public bool TryWithdrawStackCurrency(Entity<ShipyardConsoleComponent?> ent, EntityUid user)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        Entity<ShipyardConsoleComponent> console = (ent.Owner, ent.Comp);
        if (!CanWithdrawStackCurrency(console, user, out var context, out var reason))
        {
            Deny(console, user, reason);
            return false;
        }

        if (DoWithdrawStackCurrency(console, user, context))
            return true;

        Deny(console, user, "shipyard-console-transaction-failed");
        return false;
    }

    /// <summary>
    /// Проверяет разрешение снятия, доступ к консоли и наличие свободного остатка без изменения счёта.
    /// </summary>
    public bool CanWithdrawStackCurrency(Entity<ShipyardConsoleComponent?> ent, EntityUid user)
    {
        return Resolve(ent, ref ent.Comp, false) &&
               CanWithdrawStackCurrency((ent.Owner, ent.Comp), user, out _, out _);
    }

    private bool CanWithdrawStackCurrency(
        Entity<ShipyardConsoleComponent> ent,
        EntityUid user,
        out WithdrawalContext context,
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
        else if (!ent.Comp.AllowCurrencyWithdrawal || ent.Comp.CurrencyStackType == null)
            reason = "shipyard-console-withdraw-disabled";

        if (reason != null)
            return false;

        var currency = ent.Comp.CurrencyStackType!.Value;
        if (_station.GetOwningStation(ent) is not { } station)
        {
            reason = "shipyard-console-station-not-found";
            return false;
        }

        if (!_prototype.TryIndex(currency, out var prototype) ||
            !_prototype.TryIndex(prototype.Spawn, out var spawnPrototype) ||
            !spawnPrototype.TryComp<StackComponent>(out var stack, EntityManager.ComponentFactory) ||
            stack.StackTypeId != currency || stack.Unlimited)
        {
            reason = "shipyard-console-invalid-currency";
            return false;
        }

        var amount = Math.Min(GetStackCurrencyBalance(station, currency), _stack.GetMaxCount(prototype.Spawn));
        if (amount <= 0)
        {
            reason = "shipyard-console-withdraw-empty";
            return false;
        }

        context = new WithdrawalContext(station, prototype, amount);
        return true;
    }

    private bool DoWithdrawStackCurrency(Entity<ShipyardConsoleComponent> ent, EntityUid user, WithdrawalContext context)
    {
        if (!TryAdjustStackCurrencyBalance(context.Station, context.Currency.ID, -context.Amount))
            return false;

        EntityUid output;
        try
        {
            output = _stack.SpawnAtPosition(context.Amount, context.Currency, Transform(ent).Coordinates);
        }
        catch
        {
            TryAdjustStackCurrencyBalance(context.Station, context.Currency.ID, context.Amount);
            throw;
        }

        _hands.PickupOrDrop(user, output);
        _adminLogger.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(user):player} withdrew {context.Amount} {context.Currency.ID} from {ToPrettyString(ent):console}.");
        _audio.PlayPvs(ent.Comp.ConfirmSound, ent);
        return true;
    }

    private readonly record struct WithdrawalContext(EntityUid Station, StackPrototype Currency, int Amount);
}
