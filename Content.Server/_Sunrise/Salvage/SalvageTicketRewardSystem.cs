using Content.Server.Stack;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Salvage;

/// <summary>
/// Выдаёт игрокам тикеты утилизаторов.
/// </summary>
public sealed partial class SalvageTicketRewardSystem : EntitySystem
{
    [Dependency] private StackSystem _stack = default!;

    private static readonly ProtoId<StackPrototype> TicketStack = "SalvageTicket";

    /// <summary>
    /// Даёт тикеты в руки, а если они заняты, кладёт под ноги.
    /// </summary>
    public void Give(EntityUid player, int amount)
    {
        if (amount <= 0 || TerminatingOrDeleted(player))
            return;

        var tickets = _stack.SpawnAtPosition(amount, TicketStack, Transform(player).Coordinates);
        _stack.TryMergeToHands(tickets, player);
    }
}
