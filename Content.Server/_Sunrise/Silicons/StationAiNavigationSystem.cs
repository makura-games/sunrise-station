using System.Linq;
using Robust.Shared.Timing;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared._Sunrise.Silicons;
using Content.Shared.Mobs.Systems;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Containers;

namespace Content.Server._Sunrise.Silicons;

public sealed partial class StationAiNavigationSystem : EntitySystem
{
    [Dependency] private SharedStationAiSystem _ai = default!;
    [Dependency] private StationAiBorgParentSystem _parents = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private FollowerSystem _followers = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private MobStateSystem _mob = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [Dependency] private IGameTiming _clock = default!;
    private TimeSpan _nextRefresh;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StationAiTrackingComponent, ComponentShutdown>(OnTrackingShutdown);
        SubscribeLocalEvent<StationAiHeldComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<StationAiHeldComponent, StationAiJumpMessage>(OnJump);
        Subs.BuiEvents<StationAiHeldComponent>(StationAiBorgsKey.Key, subs =>
        {
            subs.Event<StationAiTrackMessage>(OnTrack);
            subs.Event<StationAiBorgCommandMessage>(OnCommand);
        });
    }

    private void OnOpened(Entity<StationAiHeldComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.Actor != ent.Owner)
            return;

        if (args.UiKey is StationAiNavigationKey)
            RefreshNavigation(ent.Owner);
        else if (args.UiKey is StationAiBorgsKey)
            RefreshBorgs(ent.Owner);
    }

    private void Refresh(EntityUid brain)
    {
        if (_ui.IsUiOpen(brain, StationAiNavigationKey.Key))
            RefreshNavigation(brain);
        if (_ui.IsUiOpen(brain, StationAiBorgsKey.Key))
            RefreshBorgs(brain);
    }

    private void RefreshNavigation(EntityUid brain)
    {
        var state = new StationAiNavigationState(GetBeacons(brain));
        if (_ui.TryGetUiState<StationAiNavigationState>(brain, StationAiNavigationKey.Key, out var previous) &&
            previous.Destinations.SequenceEqual(state.Destinations))
            return;

        _ui.SetUiState(brain, StationAiNavigationKey.Key, state);
    }

    private void RefreshBorgs(EntityUid brain)
    {
        NetEntity? tracking = TryComp<StationAiTrackingComponent>(brain, out var track)
            ? GetNetEntity(track.Target)
            : null;
        var state = new StationAiBorgsState(GetBorgs(brain), tracking, OnCooldown(brain));
        if (_ui.TryGetUiState<StationAiBorgsState>(brain, StationAiBorgsKey.Key, out var previous) &&
            previous.Tracking == state.Tracking && previous.Destinations.SequenceEqual(state.Destinations) &&
            previous.DestroyCooldown == state.DestroyCooldown)
            return;

        _ui.SetUiState(brain, StationAiBorgsKey.Key, state);
    }

    private void OnTrack(Entity<StationAiHeldComponent> ent, ref StationAiTrackMessage args)
    {
        if (args.Actor == ent.Owner && TryGetEntity(args.Target, out var target) &&
            TryTrack(ent.AsNullable(), target.Value))
            RefreshBorgs(ent.Owner);
    }

    public bool CanTrack(Entity<StationAiHeldComponent?> ent, EntityUid target, bool quiet = false)
    {
        return CanJump(ent, target, quiet) && IsBorg(target, ent.Owner) && _parents.CanUseCamera(target);
    }

    public bool TryTrack(Entity<StationAiHeldComponent?> ent, EntityUid target)
    {
        if (!CanTrack(ent, target) || !TryGetEye(ent.Owner, out _, out var eye))
            return false;

        if (TryComp<StationAiTrackingComponent>(ent, out var old))
        {
            var toggleOff = old.Target == target && old.Eye == eye && IsFollowing(old);
            RemComp<StationAiTrackingComponent>(ent);

            if (toggleOff)
                return true;
        }

        _followers.StartFollowingEntity(eye, target);

        if (Transform(eye).ParentUid != target)
        {
            _followers.StopFollowingEntity(eye, target);

            return false;
        }

        var tracking = EnsureComp<StationAiTrackingComponent>(ent);
        tracking.Target = target;
        tracking.Eye = eye;

        return true;
    }

    private bool IsFollowing(StationAiTrackingComponent tracking) =>
        !TerminatingOrDeleted(tracking.Eye) && HasComp<FollowerComponent>(tracking.Eye) &&
        Transform(tracking.Eye).ParentUid == tracking.Target;

    private void OnTrackingShutdown(Entity<StationAiTrackingComponent> ent, ref ComponentShutdown args)
    {
        var eye = ent.Comp.Eye;
        if (TerminatingOrDeleted(eye))
            return;

        if (!TerminatingOrDeleted(ent.Comp.Target))
            _followers.StopFollowingEntity(eye, ent.Comp.Target);

        // После смены карты отцепленный глаз остаётся на стороне цели.
        if (TryGetEye(ent.Owner, out var core, out var current) && current == eye && !InScope(core, eye))
            _transform.SetCoordinates(eye, Transform(core).Coordinates);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var trackers = EntityQueryEnumerator<StationAiTrackingComponent>();
        while (trackers.MoveNext(out var brain, out var track))
        {
            if (!TryGetEye(brain, out _, out var eye) || eye != track.Eye ||
                !IsFollowing(track) || !CanTrack((brain, null), track.Target, true))
                RemCompDeferred<StationAiTrackingComponent>(brain);
        }

        if (_clock.CurTime < _nextRefresh)
            return;

        _nextRefresh = _clock.CurTime + TimeSpan.FromSeconds(1);
        var brains = EntityQueryEnumerator<StationAiHeldComponent>();
        while (brains.MoveNext(out var brain, out _))
        {
            Refresh(brain);
        }
    }

    private void OnJump(Entity<StationAiHeldComponent> ent, ref StationAiJumpMessage args)
    {
        if (args.Actor == ent.Owner && args.UiKey is StationAiNavigationKey or StationAiBorgsKey &&
            TryGetEntity(args.Target, out var target) && TryJump(ent.AsNullable(), target.Value))
            Refresh(ent.Owner);
    }

    public List<StationAiDestination> GetBeacons(EntityUid brain)
    {
        var beacons = new List<StationAiDestination>();
        if (!_ai.TryGetCore(brain, out var holder) || _mob.IsDead(brain))
            return beacons;

        var core = holder.Owner;
        var maps = EntityQueryEnumerator<NavMapComponent>();
        while (maps.MoveNext(out var grid, out var map))
        {
            if (!InScope(core, grid))
                continue;

            foreach (var (id, beacon) in map.Beacons)
            {
                if (TryGetEntity(id, out var uid) && IsBeacon(uid.Value))
                    beacons.Add(new StationAiDestination(id, beacon.Text, false));
            }
        }

        return beacons;
    }

    public List<StationAiDestination> GetBorgs(EntityUid brain)
    {
        var destinations = new List<StationAiDestination>();
        if (!_ai.TryGetCore(brain, out var holder) || _mob.IsDead(brain))
            return destinations;

        var core = holder.Owner;
        var borgs = EntityQueryEnumerator<BorgChassisComponent, BorgTransponderComponent>();
        while (borgs.MoveNext(out var borg, out var chassis, out var transmitter))
        {
            if (!InScope(core, borg) || !_parents.IsLinked(borg, brain))
                continue;

            var canJump = CanJump((brain, null), borg, quiet: true);
            var status = _parents.GetTelemetry(borg, chassis, transmitter, canJump, canJump && _parents.CanUseCamera(borg));
            destinations.Add(new StationAiDestination(GetNetEntity(borg), Name(borg), true, status));
        }

        return destinations;
    }

    private bool TryGetEye(EntityUid brain, out EntityUid core, out EntityUid eye)
    {
        core = eye = default;
        if (TerminatingOrDeleted(brain) || _mob.IsDead(brain) ||
            !_ai.TryGetCore(brain, out var holder) ||
            holder.Comp is not { Remote: true, RemoteEntity: { } remote } ||
            TerminatingOrDeleted(remote) || EntityManager.IsQueuedForDeletion(remote))
            return false;

        core = holder.Owner;
        eye = remote;

        return true;
    }

    private bool InScope(EntityUid core, EntityUid target) =>
        Transform(core).MapID == Transform(target).MapID && _parents.SameStation(core, target);

    private bool IsBeacon(EntityUid uid) =>
        HasComp<ConfigurableNavMapBeaconComponent>(uid) && Transform(uid) is { Anchored: true, GridUid: { } grid } &&
        TryComp<NavMapComponent>(grid, out var map) && map.Beacons.ContainsKey(GetNetEntity(uid));

    private bool IsBorg(EntityUid uid, EntityUid brain) =>
        HasComp<BorgChassisComponent>(uid) && !_mob.IsDead(uid) &&
        !_containers.IsEntityInContainer(uid) && _parents.IsLinked(uid, brain);

    public bool CanJump(Entity<StationAiHeldComponent?> ent, EntityUid target, bool quiet = false)
    {
        if (Resolve(ent.Owner, ref ent.Comp, false) && TryGetEye(ent.Owner, out var core, out _) &&
            !TerminatingOrDeleted(target) && !EntityManager.IsQueuedForDeletion(target) &&
            InScope(core, target) && (IsBeacon(target) || IsBorg(target, ent.Owner)))
            return true;

        if (!quiet && !TerminatingOrDeleted(ent.Owner))
            _popup.PopupEntity(Loc.GetString("station-ai-navigation-unavailable"), ent.Owner, ent.Owner);
        return false;
    }

    public bool TryJump(Entity<StationAiHeldComponent?> ent, EntityUid target)
    {
        if (!CanJump(ent, target) || !TryGetEye(ent.Owner, out _, out var eye))
            return false;

        RemComp<StationAiTrackingComponent>(ent);
        _transform.SetCoordinates(eye, Transform(target).Coordinates);

        return true;
    }
}

[RegisterComponent]
public sealed partial class StationAiTrackingComponent : Component
{
    public EntityUid Target;
    public EntityUid Eye;
}
