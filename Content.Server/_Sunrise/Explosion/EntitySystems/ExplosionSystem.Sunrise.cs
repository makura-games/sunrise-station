using Content.Server._Sunrise.Explosion.EntitySystems;

// ReSharper disable once CheckNamespace
namespace Content.Server.Explosion.EntitySystems;

public sealed partial class ExplosionSystem
{
    [Dependency] private ShapedExplosiveSystem _shapedExplosive = default!;
}
