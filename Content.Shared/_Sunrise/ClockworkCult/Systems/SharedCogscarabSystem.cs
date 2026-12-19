using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Hands;
using Content.Shared.Item;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

/// <summary>
/// Ограничивает подбор когскараба в руки членами Заводного культа.
/// </summary>
public sealed partial class SharedCogscarabSystem : EntitySystem
{
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CogscarabComponent, GettingPickedUpAttemptEvent>(OnGettingPickedUpAttempt);
        SubscribeLocalEvent<CogscarabComponent, BeforeGettingEquippedHandEvent>(OnBeforeGettingEquippedHand);
    }

    private void OnGettingPickedUpAttempt(Entity<CogscarabComponent> ent, ref GettingPickedUpAttemptEvent args)
    {
        if (!_cultistQuery.HasComp(args.User))
            args.Cancel();
    }

    private void OnBeforeGettingEquippedHand(Entity<CogscarabComponent> ent, ref BeforeGettingEquippedHandEvent args)
    {
        if (!_cultistQuery.HasComp(args.User))
            args.Cancelled = true;
    }
}
