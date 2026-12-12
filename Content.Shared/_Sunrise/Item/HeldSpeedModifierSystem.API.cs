using Robust.Shared.Containers;

namespace Content.Shared.Item;

public sealed partial class HeldSpeedModifierSystem
{
    [Dependency] private SharedContainerSystem _container = default!;

    public void SetModifiers(Entity<HeldSpeedModifierComponent> entity, float walk, float sprint)
    {
        entity.Comp.WalkModifier = walk;
        entity.Comp.SprintModifier = sprint;
        Dirty(entity);

        if (_container.TryGetContainingContainer((entity.Owner, null, null), out var container))
            _movementSpeedModifier.RefreshMovementSpeedModifiers(container.Owner);
    }
}
