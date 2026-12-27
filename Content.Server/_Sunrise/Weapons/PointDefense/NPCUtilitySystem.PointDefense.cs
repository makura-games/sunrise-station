using Content.Shared.Projectiles;

#pragma warning disable IDE0130
namespace Content.Server.NPC.Systems;

public sealed partial class NPCUtilitySystem
{
    private float GetPointDefenseTargetScore(EntityUid owner, EntityUid target)
    {
        if (TryComp<ProjectileComponent>(target, out var projectile)
            && projectile.Shooter is { } shooter
            && Exists(shooter)
            && Transform(owner).GridUid is { } grid
            && Transform(shooter).GridUid == grid)
            return 0f;

        return 1f;
    }
}
