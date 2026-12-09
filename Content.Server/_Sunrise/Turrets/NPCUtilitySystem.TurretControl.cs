using Content.Shared._Sunrise.Turrets;
using Content.Shared.Mobs.Components;

// ReSharper disable once CheckNamespace
namespace Content.Server.NPC.Systems;

public sealed partial class NPCUtilitySystem
{
    [Dependency] private SharedTurretControlSystem _turretControl = default!;
    [Dependency] private EntityQuery<TurretControlComponent> _turretControlQuery = default!;

    private bool TryAddControlledTurretTargets(EntityUid owner, float vision, HashSet<EntityUid> entities)
    {
        if (!_turretControlQuery.TryComp(owner, out var control))
            return false;

        _entitySet.Clear();
        _lookup.GetEntitiesInRange(typeof(MobStateComponent), _transform.GetMapCoordinates(owner), vision, _entitySet);
        foreach (var target in _entitySet)
        {
            if (_turretControl.IsValidTarget((owner, control), target.Owner))
                entities.Add(target.Owner);
        }
        return true;
    }
}
