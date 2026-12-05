using Content.Shared.Clothing;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;

namespace Content.Shared._Sunrise.Xenobiology.Potions;

public sealed partial class SlimeSpeedPotionSystem : EntitySystem
{
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private ClothingSpeedModifierSystem _clothingSpeedModifierSystem = default!;
    [Dependency] private SharedPopupSystem _sharedPopupSystem = default!;
    
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeSpeedPotionComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<SlimeSpeedPotionComponent, GetVerbsEvent<UtilityVerb>>(OnUtilityVerb);
    }
    
    private void OnAfterInteract(Entity<SlimeSpeedPotionComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.Target.HasValue || !args.CanReach) return;
        args.Handled = true;
        if (TryDo(args.Target.Value, args.User))
            PredictedQueueDel(args.Used);
    }

    private bool TryDo(EntityUid target, EntityUid user)
    {
        if (!CanDo(target, out var clothingSpeedModifierComponent))
            return false;

        Do(target, clothingSpeedModifierComponent, user);
        return true;
    }

    private bool CanDo(EntityUid target, out ClothingSpeedModifierComponent component) =>
        _entityManager.TryGetComponent(target, out component!);

    private void Do(EntityUid target, ClothingSpeedModifierComponent clothingSpeedModifierComponent, EntityUid user)
    {
        var walk = (clothingSpeedModifierComponent.WalkModifier + 1.0F) / 2.0F;
        var sprint = (clothingSpeedModifierComponent.SprintModifier + 1.0F) / 2.0F;
        _clothingSpeedModifierSystem.SetModifiers((target, clothingSpeedModifierComponent), walk, sprint);
        _sharedPopupSystem.PopupPredicted(Loc.GetString("slime-speed-potion-applied", ("name", MetaData(target).EntityName), ("walk", clothingSpeedModifierComponent.WalkModifier), ("sprint", clothingSpeedModifierComponent.SprintModifier)), user, user);
    }

    private void OnUtilityVerb(EntityUid uid, SlimeSpeedPotionComponent slimeSpeedPotionComponent, GetVerbsEvent<UtilityVerb> args)
    {
        if (args.Target is not { Valid: true } target || !args.CanAccess)
            return;
        
        var verb = new UtilityVerb()
        {
            Act = () =>
            {
                if (TryDo(target, args.User))
                    PredictedQueueDel(uid);
            },
            Text = Loc.GetString("speed-potion-apply-text")
        };

        args.Verbs.Add(verb);
    }
}
