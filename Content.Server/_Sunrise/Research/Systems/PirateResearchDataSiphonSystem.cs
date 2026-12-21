using Content.Server._Sunrise.Research.Components;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._Sunrise.Research;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Research.Systems;

public sealed partial class PirateResearchDataSiphonSystem : EntitySystem
{
    [Dependency] private EntityQuery<ApcPowerReceiverComponent> _powerQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<ShuttleComponent> _shuttleQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PirateResearchDataSiphonComponent, ComponentStartup>(OnSiphonStartup);
        SubscribeLocalEvent<ActivePirateResearchDataSiphonComponent, ComponentShutdown>(OnActiveShutdown);
        InitializePower();
        InitializeRepair();
        InitializeUserInterface();
    }

    public bool CanActivate(
        Entity<PirateResearchDataSiphonComponent?> siphon,
        EntityUid user,
        bool quiet = false)
    {
        if (!Resolve(siphon, ref siphon.Comp) ||
            HasComp<ActivePirateResearchDataSiphonComponent>(siphon) ||
            HasComp<BrokenPirateResearchDataSiphonComponent>(siphon) ||
            HasComp<PirateResearchDataSiphonAwaitingPaymentComponent>(siphon) ||
            !_xformQuery.TryComp(siphon, out var xform) ||
            !xform.Anchored ||
            xform.GridUid is not { })
        {
            return false;
        }

        if (TryComp<PirateResearchDataSiphonCooldownComponent>(siphon, out var cooldown) &&
            cooldown.EndsAt > _timing.CurTime)
        {
            return false;
        }

        if (!IsWithinStationRange((siphon, siphon.Comp), xform))
            return false;

        if (!_powerQuery.TryComp(siphon, out var power))
            return false;

        return power.Powered || GetEffectiveInactiveCharge(siphon.Comp, power.Powered) > 0f;
    }

    public bool TryActivate(Entity<PirateResearchDataSiphonComponent?> siphon, EntityUid user)
    {
        if (!CanActivate(siphon, user) || !Resolve(siphon, ref siphon.Comp))
            return false;

        Activate((siphon, siphon.Comp));
        return true;
    }

    public bool CanDeactivate(
        Entity<PirateResearchDataSiphonComponent?> siphon,
        EntityUid user,
        bool quiet = false)
    {
        return Resolve(siphon, ref siphon.Comp) &&
               TryComp<ActivePirateResearchDataSiphonComponent>(siphon, out var active) &&
               active.ManualDisableAllowedAt <= _timing.CurTime;
    }

    public bool TryDeactivate(Entity<PirateResearchDataSiphonComponent?> siphon, EntityUid user)
    {
        if (!CanDeactivate(siphon, user) || !Resolve(siphon, ref siphon.Comp))
            return false;

        Deactivate((siphon, siphon.Comp));
        return true;
    }

    private void Activate(Entity<PirateResearchDataSiphonComponent> siphon)
    {
        if (!_xformQuery.TryComp(siphon, out var xform) ||
            xform.GridUid is not { } grid ||
            !_powerQuery.TryComp(siphon, out var power))
        {
            return;
        }

        NormalizeInactiveCharge(siphon.Comp, power.Powered);
        RemComp<PirateResearchDataSiphonCooldownComponent>(siphon);

        var active = EnsureComp<ActivePirateResearchDataSiphonComponent>(siphon);
        active.CycleEndsAt = _timing.CurTime + siphon.Comp.CycleDuration;
        active.ManualDisableAllowedAt = _timing.CurTime + siphon.Comp.ToggleLockDuration;
        active.LockedGrid = grid;

        AcquireGridLock(grid, siphon);
        AnnounceActivationIfMoved(siphon);
        _power.SetLoad((siphon, power), siphon.Comp.ActivePowerLoad);
        _appearance.SetData(siphon, PirateResearchDataSiphonVisuals.State,
            PirateResearchDataSiphonVisualState.Active);
    }

    private void Deactivate(Entity<PirateResearchDataSiphonComponent> siphon, bool startCooldown = true)
    {
        if (TryComp<ActivePirateResearchDataSiphonComponent>(siphon, out var active))
        {
            if (active.LockedGrid is { } grid)
                ReleaseGridLock(grid, siphon);

            active.LockedGrid = null;
            RemComp<ActivePirateResearchDataSiphonComponent>(siphon);
        }

        if (startCooldown)
        {
            var cooldown = EnsureComp<PirateResearchDataSiphonCooldownComponent>(siphon);
            cooldown.EndsAt = _timing.CurTime + siphon.Comp.ToggleLockDuration;
        }

        siphon.Comp.LastChargeUpdate = _timing.CurTime;
        if (_powerQuery.TryComp(siphon, out var power))
            _power.SetLoad((siphon, power), siphon.Comp.IdlePowerLoad);

        _appearance.SetData(siphon, PirateResearchDataSiphonVisuals.State,
            PirateResearchDataSiphonVisualState.Off);
    }

    private void AcquireGridLock(EntityUid grid, EntityUid siphon)
    {
        if (!_shuttleQuery.TryComp(grid, out var shuttle))
            return;

        var gridLock = EnsureComp<PirateResearchDataSiphonGridLockComponent>(grid);
        if (gridLock.Sources.Count == 0)
        {
            gridLock.WasShuttleEnabled = shuttle.Enabled;
            if (shuttle.Enabled)
                _shuttle.Disable(grid);

            shuttle.Enabled = false;
        }

        gridLock.Sources.Add(siphon);
    }

    private void ReleaseGridLock(EntityUid grid, EntityUid siphon)
    {
        if (!TryComp<PirateResearchDataSiphonGridLockComponent>(grid, out var gridLock) ||
            !gridLock.Sources.Remove(siphon) ||
            gridLock.Sources.Count != 0)
        {
            return;
        }

        if (_shuttleQuery.TryComp(grid, out var shuttle) && gridLock.WasShuttleEnabled)
        {
            _shuttle.Enable(grid, shuttle: shuttle);
            shuttle.Enabled = true;
        }

        RemComp<PirateResearchDataSiphonGridLockComponent>(grid);
    }

    private bool IsWithinStationRange(
        Entity<PirateResearchDataSiphonComponent> siphon,
        TransformComponent? siphonXform = null)
    {
        if (!_xformQuery.Resolve(siphon, ref siphonXform))
            return false;

        var siphonCoordinates = _transform.GetMapCoordinates(siphon, siphonXform);
        var stations = EntityQueryEnumerator<StationDataComponent, MainStationComponent>();
        while (stations.MoveNext(out _, out var stationData, out _))
        {
            foreach (var gridUid in stationData.Grids)
            {
                if (!_gridQuery.TryComp(gridUid, out var grid) ||
                    !_xformQuery.TryComp(gridUid, out var gridXform) ||
                    gridXform.MapID != siphonCoordinates.MapId)
                {
                    continue;
                }

                var (worldPosition, worldRotation) = _transform.GetWorldPositionRotation(gridXform);
                var bounds = new Box2Rotated(
                    grid.LocalAABB.Enlarged(siphon.Comp.MaximumStationRange),
                    worldRotation,
                    worldPosition);
                if (bounds.Contains(siphonCoordinates.Position))
                    return true;
            }
        }

        return false;
    }

    private void OnSiphonStartup(Entity<PirateResearchDataSiphonComponent> siphon, ref ComponentStartup args)
    {
        siphon.Comp.LastChargeUpdate = _timing.CurTime;
        if (_powerQuery.TryComp(siphon, out var power))
            _power.SetLoad((siphon, power), siphon.Comp.IdlePowerLoad);

        _appearance.SetData(siphon, PirateResearchDataSiphonVisuals.State,
            PirateResearchDataSiphonVisualState.Off);
    }

    private void OnActiveShutdown(Entity<ActivePirateResearchDataSiphonComponent> siphon, ref ComponentShutdown args)
    {
        if (siphon.Comp.LockedGrid is { } grid)
            ReleaseGridLock(grid, siphon);
    }

}
