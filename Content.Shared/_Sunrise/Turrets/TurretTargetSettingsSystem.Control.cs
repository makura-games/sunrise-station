using Content.Shared._Sunrise.Turrets;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Turrets;

public sealed partial class TurretTargetSettingsSystem
{
    [Dependency] private SharedTurretControlSystem _turretControl = default!;
    [Dependency] private EntityQuery<TurretControlComponent> _turretControlQuery = default!;

    private bool TryGetControlTarget(EntityUid turret, EntityUid target, out bool allowed)
    {
        allowed = false;
        if (!_turretControlQuery.TryComp(turret, out var control))
            return false;

        allowed = _turretControl.IsValidTarget((turret, control), target);
        return true;
    }
}
