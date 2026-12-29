using Content.Shared.Cargo.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Cargo;

public abstract partial class SharedCargoSystem
{
    /// <summary>
    /// Формирует одинаковое описание предметной награды для доски заданий и этикетки.
    /// </summary>
    public string GetItemRewardText(CargoBountyItemReward reward)
    {
        var item = reward.Stack is { } stack
            ? Loc.GetString(ProtoMan.Index(stack).Name, ("amount", reward.Amount))
            : ProtoMan.Index(reward.Prototype!.Value).Name;

        return Loc.GetString("salvage-job-board-item-reward", ("amount", reward.Amount), ("item", item));
    }
}
