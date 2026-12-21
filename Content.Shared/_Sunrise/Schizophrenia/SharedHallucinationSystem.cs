using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Shared._Sunrise.Schizophrenia;

/// <summary>
/// Общая (Client + Server) система обработки фантомных предметов и блокировки их реального применения с предиктом.
/// </summary>
public sealed partial class SharedHallucinationSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnAttemptShoot(Entity<HallucinationEntityComponent> ent, ref AttemptShootEvent args)
    {
        // Разрешаем выстрел только самому двойнику-фантому в момент самоубийства
        if (HasComp<HallucinationEntityComponent>(args.User))
            return;

        // Если пистолет подобрал реальный игрок и нажал на крючок — отменяем выстрел с предиктом!
        args.Cancelled = true;
        _popup.PopupEntity(Loc.GetString("schizophrenia-fake-gun-bang"), ent.Owner, args.User, PopupType.MediumCaution);

        if (!Deleted(ent.Owner))
            PredictedQueueDel(ent.Owner);
    }
}
