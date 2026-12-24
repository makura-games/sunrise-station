using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Popups;

namespace Content.Shared._Sunrise.Xenobiology.Potions;

public sealed partial class SlimeStabilizerPotionSystem : EntitySystem
{
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private SharedPopupSystem _sharedPopupSystem = default!;
    
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeStabilizerPotionComponent, AfterInteractEvent>(OnAfterInteract);
    }
    
    private void OnAfterInteract(Entity<SlimeStabilizerPotionComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.Target.HasValue || !args.CanReach) return;
        args.Handled = true;
        if (TryDo(args.Target.Value, args.User))
            PredictedQueueDel(args.Used);
    }

    private bool TryDo(EntityUid target, EntityUid user)
    {
        if (!CanDo(target, out var slime))
        {
            if (_entityManager.TryGetComponent<SlimeComponent>(target, out _))
                _sharedPopupSystem.PopupPredicted(Loc.GetString("slime-stabilizer-potion-min-chance", ("name", MetaData(target).EntityName)), user, user);
            return false;
        }
        Do(target, slime, user);
        return true;
    }

    private bool CanDo(EntityUid target, out SlimeComponent slime)
    {
        if (!_entityManager.TryGetComponent(target, out slime!))
            return false;

        return WouldReduceMutationChance(slime);
    }

    public static bool WouldReduceMutationChance(SlimeComponent slime)
    {
        var nextBaseChance = FixedPoint2.Clamp(
            slime.MutationChance + FixedPoint2.New((float) SlimeStabilizerPotionComponent.MutationChangeAmount),
            FixedPoint2.Zero,
            FixedPoint2.New(1));
        var nextChance = FixedPoint2.Clamp(
            nextBaseChance + slime.SlimeMutationChanceModifier,
            FixedPoint2.Zero,
            FixedPoint2.New(1));

        return slime.ActualMutationChance > nextChance;
    }

    private void Do(EntityUid target, SlimeComponent slime, EntityUid user)
    {
        slime.MutationChance = FixedPoint2.Clamp(
            slime.MutationChance + FixedPoint2.New((float) SlimeStabilizerPotionComponent.MutationChangeAmount),
            FixedPoint2.Zero,
            FixedPoint2.New(1));
        Dirty(target, slime);
        _sharedPopupSystem.PopupPredicted(Loc.GetString("slime-stabilizer-potion-applied", ("name", MetaData(target).EntityName), ("chance", slime.ActualMutationChance.Float() * 100F)), user, user);
    }
}
