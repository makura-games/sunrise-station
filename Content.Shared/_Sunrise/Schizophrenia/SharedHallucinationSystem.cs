using Content.Shared.Hands;
using Content.Shared.Item;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Shared._Sunrise.Schizophrenia;

/// <summary>
/// Общая (Client + Server) система обработки фантомных предметов и их бесшумного исчезновения при попытке подбора или использования.
/// </summary>
public sealed partial class SharedHallucinationSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnAttemptPickup(Entity<HallucinationEntityComponent> ent, ref GettingPickedUpAttemptEvent args)
    {
        if (HasComp<HallucinationEntityComponent>(args.User))
            return;

        args.Cancel();

        if (!Deleted(ent.Owner))
            PredictedQueueDel(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnEquippedHand(Entity<HallucinationEntityComponent> ent, ref GotEquippedHandEvent args)
    {
        if (HasComp<HallucinationEntityComponent>(args.User))
            return;

        if (!Deleted(ent.Owner))
            PredictedQueueDel(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnAttemptShoot(Entity<HallucinationEntityComponent> ent, ref AttemptShootEvent args)
    {
        if (HasComp<HallucinationEntityComponent>(args.User))
            return;

        args.Cancelled = true;

        if (!Deleted(ent.Owner))
            PredictedQueueDel(ent.Owner);
    }
}
