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
        if (!Resolve(ent, ref ent.Comp, false) ||
            !CanWithdrawStackCurrency((ent.Owner, ent.Comp), user, out var context))
            return false;

        return DoWithdrawStackCurrency((ent.Owner, ent.Comp), user, context);
    }

    /// <summary>
    /// Проверяет разрешение снятия, доступ к консоли и наличие свободного остатка без изменения счёта.
    /// </summary>
    public bool CanWithdrawStackCurrency(Entity<ShipyardConsoleComponent?> ent, EntityUid user)
    {
        return Resolve(ent, ref ent.Comp, false) &&
               CanWithdrawStackCurrency((ent.Owner, ent.Comp), user, out _);
    }

    private bool CanWithdrawStackCurrency(
        Entity<ShipyardConsoleComponent> ent,
        EntityUid user,
        out WithdrawalContext context)
    {
        context = default;
        if (!ent.Comp.AllowCurrencyWithdrawal || ent.Comp.CurrencyStackType is not { } currency ||
            !Exists(user) || !_interaction.InRangeAndAccessible((user, null), (ent.Owner, null)) ||
            !_access.IsAllowed(user, ent) || IsConsoleBroken(ent) ||
            _station.GetOwningStation(ent) is not { } station)
            return false;

        if (!_prototype.TryIndex(currency, out var prototype) ||
            !_prototype.TryIndex(prototype.Spawn, out var spawnPrototype) ||
            !spawnPrototype.TryComp<StackComponent>(out var stack, EntityManager.ComponentFactory) ||
            stack.StackTypeId != currency || stack.Unlimited)
            return false;

        var amount = Math.Min(GetStackCurrencyBalance(station, currency), _stack.GetMaxCount(prototype.Spawn));
        if (amount <= 0)
            return false;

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
