using Content.Server.Explosion.EntitySystems;
using Content.Shared.Defects.Components;
using Content.Shared.Defects.Systems;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Random;

namespace Content.Server.Defects.Systems;

/// <summary>
/// Triggers a localised explosion at the gun's position on a per-shot roll.
/// The explosion is centred on the weapon tile so it naturally damages anyone
/// standing there, including the shooter.
/// </summary>
public sealed partial class BackfireDefectSystem : EntitySystem
{
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DefectSystem _defectSystem = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BackfireDefectComponent, GunShotEvent>(OnGunShot);
    }

    private void OnGunShot(Entity<BackfireDefectComponent> ent, ref GunShotEvent args)
    {
        var severity = _defectSystem.GetDefectSeverityMultiplier(ent.Owner);
        var chance = Math.Clamp(ent.Comp.BackfireChance * severity, 0f, 1f);
        if (!_random.Prob(chance))
            return;

        _explosion.QueueExplosion(
            ent.Owner,
            ent.Comp.ExplosionTypeId,
            ent.Comp.TotalIntensity * severity,
            ent.Comp.IntensitySlope,
            ent.Comp.MaxIntensity * severity,
            tileBreakScale: 0f,
            maxTileBreak: 0,
            canCreateVacuum: false,
            user: args.User);
    }
}
