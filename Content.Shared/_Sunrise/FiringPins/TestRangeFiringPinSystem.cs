using Content.Shared.Emag.Systems;

namespace Content.Shared._Sunrise.FiringPins;

public sealed partial class TestRangeFiringPinSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TestRangeFiringPinComponent, FiringPinFireAttemptEvent>(OnFireAttempt);
        SubscribeLocalEvent<TestRangeFiringPinComponent, GotEmaggedEvent>(OnEmagged);
    }

    private void OnFireAttempt(Entity<TestRangeFiringPinComponent> ent, ref FiringPinFireAttemptEvent args)
    {
        if (ent.Comp.Emagged)
            return;

        var coordinates = Transform(args.Gun).Coordinates;
        foreach (var range in _lookup.GetEntitiesInRange<FiringRangeComponent>(coordinates, 15f, LookupFlags.Approximate | LookupFlags.Uncontained))
        {
            var transform = Transform(range.Owner);
            if (range.Comp.RequireAnchored && !transform.Anchored)
                continue;

            if (coordinates.TryDistance(EntityManager, transform.Coordinates, out var distance) && distance <= range.Comp.Radius)
                return;
        }

        args.Cancelled = true;
    }

    private void OnEmagged(Entity<TestRangeFiringPinComponent> ent, ref GotEmaggedEvent args)
    {
        if (ent.Comp.Emagged)
            return;

        ent.Comp.Emagged = true;
        Dirty(ent);
        args.Handled = true;
    }
}
