using Content.Server.Ghost.Roles.Components;
using Content.Shared._Sunrise.Xenobiology.Potions;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;

namespace Content.Server._Sunrise.Xenobiology.Potions;

public sealed partial class SlimeSentiencePotionComponentSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _sharedMindSystem = default!;
    [Dependency] private EntityManager _entityManager = default!;
    
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeSentiencePotionComponent, AfterInteractEvent>(OnAfterInteract);
    }

    private void OnAfterInteract(Entity<SlimeSentiencePotionComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.Target.HasValue || !args.CanReach) return;
        args.Handled = true;
        if (TryComp(args.Target.Value, out GhostRoleComponent? ghostRole))
            return;
        if (_entityManager.HasComponent<MindContainerComponent>(args.Target.Value))
            return;

        _sharedMindSystem.MakeSentient(args.Target.Value);

        ghostRole = AddComp<GhostRoleComponent>(args.Target.Value);
        EnsureComp<GhostTakeoverAvailableComponent>(args.Target.Value);

        ghostRole.RoleName = MetaData(args.Target.Value).EntityName;
        ghostRole.RoleDescription = Loc.GetString("ghost-role-information-slime-sentience-potion-description");
        
        PredictedQueueDel(args.Used);
    }
}
