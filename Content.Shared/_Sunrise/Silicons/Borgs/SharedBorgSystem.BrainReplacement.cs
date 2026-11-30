using Content.Shared.Silicons.Borgs.Components;

namespace Content.Shared.Silicons.Borgs;

public abstract partial class SharedBorgSystem
{
    private readonly HashSet<EntityUid> _replacingBrains = new();

    public bool IsReplacingBrain(EntityUid chassis)
    {
        return _replacingBrains.Contains(chassis);
    }

    /// <summary>
    /// Заменяет установленный мозг, сохраняя разум и управление в шасси во время замены.
    /// </summary>
    public bool TryReplaceBrain(Entity<BorgChassisComponent> chassis, EntityUid replacement)
    {
        var container = chassis.Comp.BrainContainer;
        if (chassis.Comp.BrainEntity is not { } oldBrain ||
            TerminatingOrDeleted(chassis) ||
            !_container.CanInsert(replacement, container, assumeEmpty: true) ||
            !_replacingBrains.Add(chassis.Owner))
        {
            return false;
        }

        try
        {
            if (!_container.Remove(oldBrain, container, force: true))
                return false;

            if (_container.Insert(replacement, container))
                return true;

            _container.Insert(oldBrain, container, force: true);
            return false;
        }
        finally
        {
            _replacingBrains.Remove(chassis.Owner);
        }
    }
}
