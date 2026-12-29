using Content.Shared._Sunrise.Combat;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Interaction;

public sealed partial class InteractionPopupSystem
{
    [Dependency] private SharedCombatActionSystem _combatActions = default!;

    private void ResolveHug(EntityUid user, EntityUid target)
    {
        if (_netMan.IsServer)
            _combatActions.ResolveAction(new(_combatActions.NextId(), user, target, SunriseCombatAction.Hug));
    }
}
