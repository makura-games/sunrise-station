using Content.Shared.Construction.Components;
using Content.Shared.Station;

namespace Content.Shared._Sunrise.Pirate;

/// <summary>
/// Запрещает крепление пиратского поглотителя энергии на собственной базе пиратов.
/// </summary>
public sealed partial class PiratePowerSinkSystem : EntitySystem
{
    [Dependency] private SharedStationSystem _station = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PiratePowerSinkComponent, AnchorAttemptEvent>(OnAnchorAttempt);
    }

    private void OnAnchorAttempt(Entity<PiratePowerSinkComponent> ent, ref AnchorAttemptEvent args)
    {
        if (args.Cancelled || CanAnchor(ent))
            return;

        args.FailMessage = Loc.GetString("anchorable-fail-not-on-station");
        args.Cancel();
    }

    private bool CanAnchor(Entity<PiratePowerSinkComponent> ent)
    {
        return _station.GetOwningStation(ent.Owner) is { } station &&
               !HasComp<PirateStationComponent>(station);
    }
}
