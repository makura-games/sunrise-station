using Content.Shared._Sunrise.Combat;
using Content.Shared.Inventory.VirtualItem;

// ReSharper disable once CheckNamespace
namespace Content.Server.Hands.Systems;

public sealed partial class HandsSystem
{
    [Dependency] private SharedCombatContestSystem _contest = default!;

    private float GetSunriseThrowRange(EntityUid user, EntityUid item, float range)
    {
        return HasComp<VirtualItemComponent>(item) ? range : range * _contest.ThrowRangeFactor(user);
    }
}
