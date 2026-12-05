using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Bible.Components;
using Content.Shared.Interaction;
using Content.Shared.Timing.Components;
using Robust.Shared.Map;

namespace Content.Shared.Bible;

public sealed partial class BibleSystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;

    private bool TryRevealClockworkStructures(AfterInteractEvent args, EntityUid bible, UseDelayComponent useDelay)
    {
        if (!_net.IsServer || args.Handled || !HasComp<BibleUserComponent>(args.User))
            return false;

        if (args.Target is { } target && !HasComp<ClockworkStructureComponent>(target))
            return false;

        if (!_interaction.InRangeUnobstructed(args.User, args.ClickLocation, predicate: uid => uid == args.Target))
            return false;

        var ev = new BibleTileHitEvent(args.ClickLocation);
        RaiseLocalEvent(ref ev);
        if (!ev.Revealed)
            return false;

        args.Handled = true;
        _delay.TryResetDelay((bible, useDelay));
        return true;
    }
}

[ByRefEvent]
public record struct BibleTileHitEvent(EntityCoordinates Coordinates, bool Revealed = false);
