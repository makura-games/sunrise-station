using Content.Shared.Interaction;
using Content.Shared.Projectiles;

namespace Content.Shared._Sunrise.Combat;

public sealed partial class SunriseEmbeddedProjectileAccessibilitySystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EmbeddableProjectileComponent, AccessibleOverrideEvent>(OnAccessibleOverride);
    }

    private void OnAccessibleOverride(Entity<EmbeddableProjectileComponent> ent, ref AccessibleOverrideEvent args)
    {
        if (args.Accessible || args.Target != ent.Owner || ent.Comp.EmbeddedIntoUid is not { } embeddedInto
            || !_interaction.CanAccess(args.User, embeddedInto))
            return;

        args.Accessible = true;
        args.Handled = true;
    }
}
