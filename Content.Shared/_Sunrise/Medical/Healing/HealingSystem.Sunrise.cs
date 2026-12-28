using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Whitelist;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Medical.Healing;

public sealed partial class HealingSystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    /// <summary>
    /// Проверяет, проходят ли пользователь и цель вайтлисты компонента <see cref="HealingComponent"/>.
    /// </summary>
    private bool PassesWhitelists(HealingComponent healing, EntityUid target, EntityUid user)
    {
        if (healing.UserWhitelist != null && !_whitelist.IsWhitelistPass(healing.UserWhitelist, user))
            return false;

        if (healing.TargetWhitelist != null && !_whitelist.IsWhitelistPass(healing.TargetWhitelist, target))
            return false;

        return true;
    }

    /// <summary>
    /// Проверяет, достаточно ли единиц в стаке для запуска лечения/ремонта, и при нехватке показывает попап.
    /// </summary>
    private bool HasRequiredStack(Entity<HealingComponent> healing, EntityUid target, EntityUid user)
    {
        var cost = Math.Max(1, healing.Comp.StackCost);
        if (!TryComp<StackComponent>(healing, out var stack))
            return true;

        if (stack.Unlimited || stack.Count >= cost)
            return true;

        if (cost > 1 && healing.Comp.InsufficientStackPopup is { } popup)
            _popupSystem.PopupEntity(Loc.GetString(popup, ("count", cost)), target, user, PopupType.SmallCaution);

        return false;
    }

    /// <summary>
    /// Списывает требуемое число единиц стака после применения лечения и сообщает, нужно ли остановить повтор.
    /// </summary>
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
            if (cost > 1 && healing.Comp.InsufficientStackPopup is { } popup)
                _popupSystem.PopupEntity(Loc.GetString(popup, ("count", cost)), target, user, PopupType.SmallCaution);

            dontRepeat = true;
            return false;
        }

        dontRepeat = !stackComp.Unlimited && _stacks.GetCount((healing.Owner, stackComp)) < cost;
        return true;
    }
}
