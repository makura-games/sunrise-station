using Content.Shared.Interaction;
using Content.Shared.Popups;

namespace Content.Shared._Sunrise.Xenobiology.Potions;

public sealed partial class SlimeSteroidPotionSystem : EntitySystem
{
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private SharedPopupSystem _sharedPopupSystem = default!;
    
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeSteroidPotionComponent, AfterInteractEvent>(OnAfterInteract);
    }
    
    private void OnAfterInteract(Entity<SlimeSteroidPotionComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.Target.HasValue || !args.CanReach) return;
        args.Handled = true;
        if (TryDo(args.Target.Value, args.User))
            PredictedQueueDel(args.Used);
    }

    private bool TryDo(EntityUid target, EntityUid user)
    {
        if (!CanDo(target, out var slime))
            return false;
        Do(target, slime, user);
        return true;
    }

    private bool CanDo(EntityUid target, out SlimeComponent slime) =>
        _entityManager.TryGetComponent(target, out slime!);

    private void Do(EntityUid target, SlimeComponent slime, EntityUid user)
    {
        slime.SlimeSteroidAmount += 1;
        Dirty(target, slime);
        _sharedPopupSystem.PopupPredicted(Loc.GetString("slime-steroid-potion-applied", ("name", MetaData(target).EntityName), ("count", slime.SlimeSteroidAmount)), user, user);
    }
}
