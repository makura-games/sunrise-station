using System.Diagnostics.CodeAnalysis;
using Content.Server._Sunrise.Planets;
using Content.Server.Station.Systems;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.NPC;
using Content.Shared.Physics;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Shared.Teleportation.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Server._Sunrise.Jaunter;

/// <summary>
/// Прыжковые маяки: выводят с планеты к её станции и закрывают за собой портал.
/// </summary>
public sealed partial class JaunterSystem : EntitySystem
{
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private LinkedEntitySystem _link = default!;
    [Dependency] private PlanetSystem _planet = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private TurfSystem _turf = default!;

    [Dependency] private EntityQuery<ActiveNPCComponent> _npcQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<JaunterComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<JaunterPortalComponent, PreventCollideEvent>(OnPreventCollide);

        // Сам портал отпускает того, кого тащат, и забирает только ведущего, поэтому груз отправляем раньше него.
        SubscribeLocalEvent<JaunterPortalComponent, StartCollideEvent>(
            OnStartCollide,
            before: [typeof(SharedPortalSystem)]);
    }

    private void OnUseInHand(Entity<JaunterComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        if (TryFindExit(ent, args.User, out var exit, out var refusal))
            Open(ent, args.User, exit);
        else
            _popup.PopupEntity(Loc.GetString(refusal.Value), args.User, args.User);
    }

    private void OnPreventCollide(Entity<JaunterPortalComponent> ent, ref PreventCollideEvent args)
    {
        if (_npcQuery.HasComp(args.OtherEntity))
            args.Cancelled = true;
    }

    private void OnStartCollide(Entity<JaunterPortalComponent> ent, ref StartCollideEvent args)
    {
        if (!args.OtherFixture.Hard ||
            !TryComp<PullerComponent>(args.OtherEntity, out var puller) || puller.Pulling is not { } pulled ||
            !TryComp<PullableComponent>(pulled, out var pullable) ||
            !_link.GetLink(ent, out var exit) ||
            !_pulling.TryStopPull(pulled, pullable))
        {
            return;
        }

        // Он и сам мог кого-то тащить, а сцепка, пережившая прыжок, стянет обоих на полпути к станции.
        if (_pulling.GetPulling(pulled) is { } dragged && TryComp<PullableComponent>(dragged, out var draggedPullable))
            _pulling.TryStopPull(dragged, draggedPullable);

        _transform.SetCoordinates(pulled, Transform(exit.Value).Coordinates);
    }

    private void Open(Entity<JaunterComponent> ent, EntityUid user, EntityCoordinates destination)
    {
        var portal = SpawnAtPosition(ent.Comp.Portal, Transform(user).Coordinates);
        var exit = SpawnAtPosition(ent.Comp.Exit, destination);
        _link.TryLink(portal, exit, deleteOnEmptyLinks: true);

        // Спящее тело портал не заметит, пока оно не сдвинется.
        _physics.WakeBody(user);

        _popup.PopupCoordinates(
            Loc.GetString("sunrise-jaunter-opened"),
            Transform(portal).Coordinates,
            PopupType.Medium);
        _adminLogger.Add(
            LogType.Teleport,
            LogImpact.Medium,
            $"{ToPrettyString(user):player} opened a portal at {Transform(portal).Coordinates:coordinates} " +
            $"to {destination:targetCoordinates} with {ToPrettyString(ent):tool}");

        QueueDel(ent);
    }

    /// <summary>
    /// Выбирает маяк станции, к которому откроется портал.
    /// </summary>
    /// <param name="ent">Прыжковый маяк.</param>
    /// <param name="user">Кто его включил.</param>
    /// <param name="exit">Где откроется выход.</param>
    /// <param name="refusal">Почему портал не открыть.</param>
    private bool TryFindExit(
        Entity<JaunterComponent> ent,
        EntityUid user,
        out EntityCoordinates exit,
        [NotNullWhen(false)] out LocId? refusal)
    {
        exit = default;
        refusal = null;

        if (!_planet.TryGetPlanet(user, out var planet) || planet.Comp.Station is not { } station)
        {
            refusal = new LocId("sunrise-jaunter-no-station");
            return false;
        }

        // На самой станции маяк был бы отмычкой к любым дверям.
        var xform = Transform(user);
        if (xform.GridUid is { } grid && grid != xform.MapUid && _station.GetOwningStation(grid) == station)
        {
            refusal = new LocId("sunrise-jaunter-on-station");
            return false;
        }

        var best = ent.Comp.Beacons.Count;
        var query = EntityQueryEnumerator<NavMapBeaconComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var beacon, out var beaconXform))
        {
            if (!beacon.Enabled || !beaconXform.Anchored || Prototype(uid) is not { } prototype)
                continue;

            var priority = ent.Comp.Beacons.IndexOf(prototype.ID);
            if (priority < 0 || priority >= best ||
                _station.GetOwningStation(uid, beaconXform) != station ||
                !IsPassable(beaconXform.Coordinates))
            {
                continue;
            }

            best = priority;
            exit = beaconXform.Coordinates;
        }

        if (best < ent.Comp.Beacons.Count)
            return true;

        refusal = new LocId("sunrise-jaunter-no-beacon");
        return false;
    }

    private bool IsPassable(EntityCoordinates coordinates)
    {
        return _turf.TryGetTileRef(coordinates, out var tile) &&
               !_turf.IsSpace(tile.Value) &&
               !_turf.IsTileBlocked(tile.Value, CollisionGroup.MobMask);
    }
}
