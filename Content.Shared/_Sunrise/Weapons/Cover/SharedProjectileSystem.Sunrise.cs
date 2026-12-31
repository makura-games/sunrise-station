using Content.Shared._Starlight.Weapons.Cover.Systems;

namespace Content.Shared.Projectiles;

public abstract partial class SharedProjectileSystem
{
    [Dependency] private SharedProjectileCoverSystem _projectileCover = default!;

    private void RememberCoverOrigin(EntityUid projectile)
        => _projectileCover.ResetProjectileOrigin(projectile);
}
