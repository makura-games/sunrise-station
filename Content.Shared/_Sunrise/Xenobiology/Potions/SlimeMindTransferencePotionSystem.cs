using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;

namespace Content.Shared._Sunrise.Xenobiology.Potions;

public sealed partial class SlimeMindTransferencePotionSystem : EntitySystem
{
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private SharedMindSystem _sharedMindSystem = default!;
    
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeMindTransferencePotionComponent, AfterInteractEvent>(OnAfterInteract);
    }
    
    private void OnAfterInteract(Entity<SlimeMindTransferencePotionComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.Target.HasValue || !args.CanReach) return;
        args.Handled = true;
        if (TryTransfer(args.User, args.Target.Value))
            PredictedQueueDel(args.Used);
    }

    public bool TryTransfer(EntityUid user, EntityUid target)
    {
        if (!CanTransfer(user, target, out var mind))
            return false;

        DoTransfer(mind, target);
        return true;
    }

    private bool CanTransfer(EntityUid user, EntityUid target, out EntityUid mind)
    {
        mind = EntityUid.Invalid;
        if (!_entityManager.TryGetComponent<MindContainerComponent>(user, out var userContainer) ||
            !_entityManager.TryGetComponent<MindContainerComponent>(target, out var targetContainer) ||
            userContainer.Mind is not { } userMind ||
            targetContainer.HasMind)
        {
            return false;
        }

        mind = userMind;
        return true;
    }

    private void DoTransfer(EntityUid mind, EntityUid target) =>
        _sharedMindSystem.TransferTo(mind, target);
}
