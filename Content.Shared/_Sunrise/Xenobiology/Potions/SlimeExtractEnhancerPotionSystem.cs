using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared._Sunrise.Xenobiology;

namespace Content.Shared._Sunrise.Xenobiology.Potions;

public sealed partial class SlimeExtractEnhancerPotionSystem : EntitySystem
{
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private SharedPopupSystem _sharedPopupSystem = default!;
    
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeExtractEnhancerPotionComponent, AfterInteractEvent>(OnAfterInteract);
    }
    
    private void OnAfterInteract(Entity<SlimeExtractEnhancerPotionComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.Target.HasValue || !args.CanReach) return;
        args.Handled = true;
        if (TryDo(args.Target.Value, args.User))
            PredictedQueueDel(args.Used);
    }

    private bool TryDo(EntityUid target, EntityUid user)
    {
        if (!CanDo(target, out var extract))
            return false;
        Do(target, extract, user);
        return true;
    }

    private bool CanDo(EntityUid target, out SlimeExtractComponent extract) =>
        _entityManager.TryGetComponent(target, out extract!);

    private void Do(EntityUid target, SlimeExtractComponent extract, EntityUid user)
    {
        extract.RemainingUses++;
        Dirty(target, extract);
        _entityManager.EntitySysManager.GetEntitySystem<SlimeExtractSystem>().RefreshReactions(target);
        _sharedPopupSystem.PopupPredicted(Loc.GetString("slime-extract-enhancer-potion-applied", ("name", MetaData(target).EntityName), ("count", extract.RemainingUses)), user, user);
    }
}
