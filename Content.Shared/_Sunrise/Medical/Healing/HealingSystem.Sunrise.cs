using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Whitelist;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Medical.Healing;

public sealed partial class HealingSystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    private bool PassesWhitelists(HealingComponent healing, EntityUid target, EntityUid user)
    {
        return _whitelist.IsWhitelistPassOrNull(healing.UserWhitelist, user) &&
               _whitelist.IsWhitelistPassOrNull(healing.TargetWhitelist, target);
    }

    private bool HasRequiredStack(Entity<HealingComponent> healing, StackComponent stack, EntityUid target, EntityUid user)
    {
        var cost = Math.Max(1, healing.Comp.StackCost);
        if (stack.Unlimited || stack.Count >= cost)
            return true;

        ShowInsufficientStackPopup(healing.Comp, cost, target, user);
        return false;
    }

    private void ShowInsufficientStackPopup(HealingComponent healing, int cost, EntityUid target, EntityUid user)
    {
        if (cost > 1 && healing.InsufficientStackPopup is { } popup)
            _popupSystem.PopupEntity(Loc.GetString(popup, ("count", cost)), target, user, PopupType.SmallCaution);
    }

    private bool TryConsumeRequiredStack(
        Entity<HealingComponent> healing,
        StackComponent stackComp,
        EntityUid target,
        EntityUid user,
        out bool dontRepeat)
    {
        var cost = Math.Max(1, healing.Comp.StackCost);
        if (!_stacks.TryUse((healing.Owner, stackComp), cost))
        {
            ShowInsufficientStackPopup(healing.Comp, cost, target, user);

            dontRepeat = true;
            return false;
        }

        dontRepeat = !stackComp.Unlimited && _stacks.GetCount((healing.Owner, stackComp)) < cost;
        return true;
    }
}
