using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Defects.Systems;
using Robust.Shared.Network;
using Robust.Shared.Random;

namespace Content.Shared.Weapons.Ranged.Systems;

// Randomizes shots-per-burst each time a burst completes for guns with GunBurstVarianceDefectComponent.
public sealed partial class GunBurstVarianceSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private DefectSystem _defectSystem = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GunBurstVarianceDefectComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<GunBurstVarianceDefectComponent, GunRefreshModifiersEvent>(OnRefreshModifiers);
        SubscribeLocalEvent<GunBurstVarianceDefectComponent, GunShotEvent>(OnGunShot);
    }

    private void OnMapInit(Entity<GunBurstVarianceDefectComponent> ent, ref MapInitEvent args)
    {
        if (_net.IsClient)
            return;

        ent.Comp.CurrentShots = RollShots(ent);
        Dirty(ent, ent.Comp);

        if (HasComp<GunComponent>(ent.Owner))
            _gun.RefreshModifiers(ent.Owner);
    }

    private void OnRefreshModifiers(Entity<GunBurstVarianceDefectComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if (ent.Comp.CurrentShots <= 0)
            return;

        args.ShotsPerBurst = ent.Comp.CurrentShots;
    }

    private void OnGunShot(Entity<GunBurstVarianceDefectComponent> ent, ref GunShotEvent args)
    {
        if (!TryComp<GunComponent>(ent.Owner, out var gun))
            return;

        if (gun.SelectedMode != SelectiveFire.Burst || gun.BurstActivated)
            return;

        // Burst just ended ? re-roll for the next one.
        if (_net.IsClient)
            return;

        ent.Comp.CurrentShots = RollShots(ent);
        Dirty(ent, ent.Comp);
        _gun.RefreshModifiers(ent.Owner);
    }

    private int RollShots(Entity<GunBurstVarianceDefectComponent> ent)
    {
        var severity = _defectSystem.GetDefectSeverityMultiplier(ent.Owner);
        var minShots = Math.Max(1, (int) MathF.Round(1f + (ent.Comp.MinShots - 1) * severity));
        var maxShots = Math.Max(minShots, (int) MathF.Round(1f + (ent.Comp.MaxShots - 1) * severity));
        return _random.Next(minShots, maxShots + 1);
    }
}
