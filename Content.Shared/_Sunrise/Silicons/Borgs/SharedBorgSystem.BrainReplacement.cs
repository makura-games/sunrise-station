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
            TerminatingOrDeleted(replacement) || EntityManager.IsQueuedForDeletion(replacement) ||
            !_container.CanInsert(replacement, container, assumeEmpty: true) ||
            !_replacingBrains.Add(chassis.Owner))
        {
            return false;
        }

        var inserted = false;
        try
        {
            if (!_container.Remove(oldBrain, container, force: true))
                return false;

            inserted = _container.Insert(replacement, container) && chassis.Comp.BrainEntity == replacement &&
                !TerminatingOrDeleted(replacement) && !EntityManager.IsQueuedForDeletion(replacement);
            return inserted;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to replace brain in {ToPrettyString(chassis.Owner)}: {e}");
            return false;
        }
        finally
        {
            try
            {
                if (!inserted && chassis.Comp.BrainEntity != oldBrain)
                {
                    if (container.ContainedEntity is { } current)
                        _container.Remove(current, container, force: true);
                    if (!_container.Insert(oldBrain, container, force: true) || chassis.Comp.BrainEntity != oldBrain)
                    {
                        // При невозможности отката сохраняем разум в старом мозге и выключаем пустое шасси.
                        if (_mind.TryGetMind(chassis.Owner, out var mindId, out var mind))
                            _mind.TransferTo(mindId, oldBrain, mind: mind);
                        SetActive(chassis, false);
                    }
                }
            }
            finally
            {
                _replacingBrains.Remove(chassis.Owner);
            }
        }
    }
}
