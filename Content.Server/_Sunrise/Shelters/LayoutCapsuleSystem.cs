using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.TileLayouts;
using Content.Shared._Sunrise.Shelters;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;

namespace Content.Server._Sunrise.Shelters;

/// <summary>
/// Раскрывает капсулы с постройками. Постройка становится частью карты, поэтому крыша защищает в ней от погоды.
/// </summary>
public sealed partial class LayoutCapsuleSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private PlanetSystem _planet = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TileLayoutSystem _layout = default!;

    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    private readonly HashSet<Entity<ItemComponent>> _items = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LayoutCapsuleComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<LayoutCapsuleComponent, LayoutCapsuleDoAfterEvent>(OnDoAfter);
    }

    private void OnUseInHand(Entity<LayoutCapsuleComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryPrepare(ent, args.User);
    }

    private void OnDoAfter(Entity<LayoutCapsuleComponent> ent, ref LayoutCapsuleDoAfterEvent args)
    {
        foreach (var warning in ent.Comp.Warnings)
        {
            QueueDel(warning);
        }

        ent.Comp.Warnings.Clear();

        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        TryDeploy(ent, args.User);
    }

    private void TryPrepare(Entity<LayoutCapsuleComponent> ent, EntityUid user)
    {
        var centre = _transform.GetGridOrMapTilePosition(user);
        if (!TryGetSite(ent, user, centre, out var ground))
            return;

        var args = new DoAfterArgs(EntityManager, user, ent.Comp.Delay, new LayoutCapsuleDoAfterEvent(), ent, used: ent)
        {
            NeedHand = true,
            BreakOnMove = true,
        };

        // Мгновенная подготовка заканчивается ещё внутри TryStartDoAfter, и капсула раскрывается сразу.
        ent.Comp.Centre = centre;
        if (!_doAfter.TryStartDoAfter(args) || EntityManager.IsQueuedForDeletion(ent))
            return;

        foreach (var tile in _layout.GetSolidTiles(ProtoMan.Index(ent.Comp.Layout), centre))
        {
            var coordinates = _map.GridTileToLocal(ground.Owner, ground.Comp, tile);
            ent.Comp.Warnings.Add(SpawnAtPosition(ent.Comp.WarningEffect, coordinates));
        }

        _audio.PlayPvs(ent.Comp.StartSound, ent);
        _popup.PopupEntity(Loc.GetString("sunrise-shelters-capsule-preparing"), user, PopupType.MediumCaution);
    }

    private void TryDeploy(Entity<LayoutCapsuleComponent> ent, EntityUid user)
    {
        // За время подготовки на площадку мог кто-то зайти.
        if (!TryGetSite(ent, user, ent.Comp.Centre, out var ground))
            return;

        var layout = ProtoMan.Index(ent.Comp.Layout);
        var centre = ent.Comp.Centre;

        SweepItems(ground, centre, layout);
        _layout.ClearTerrain(ground, centre, layout);
        _layout.Place(ground, centre, layout);

        var coordinates = _map.GridTileToLocal(ground.Owner, ground.Comp, centre);
        _audio.PlayPvs(ent.Comp.DeploySound, coordinates);
        _adminLogger.Add(
            LogType.EntitySpawn,
            LogImpact.Medium,
            $"{ToPrettyString(user):player} deployed {layout.ID} with {ToPrettyString(ent):tool} " +
            $"at {coordinates:coordinates}");

        QueueDel(ent);
    }

    /// <summary>
    /// Проверяет площадку. Если она не подходит, объясняет почему прямо у того тайла, который мешает.
    /// </summary>
    private bool TryGetSite(
        Entity<LayoutCapsuleComponent> ent,
        EntityUid user,
        Vector2i centre,
        out Entity<MapGridComponent> ground)
    {
        ground = default;

        // На обшивке крыша и воздух свои, а у голого космоса нет земли.
        var xform = Transform(user);
        if (xform.GridUid is not { } gridUid || gridUid != xform.MapUid || !_gridQuery.TryComp(gridUid, out var grid))
        {
            _popup.PopupEntity(Loc.GetString("sunrise-shelters-capsule-no-ground"), user, user);
            return false;
        }

        ground = (gridUid, grid);
        var layout = ProtoMan.Index(ent.Comp.Layout);

        if (IsNearPoi(gridUid, _layout.GetBounds(layout, centre)))
        {
            _popup.PopupEntity(Loc.GetString("sunrise-shelters-capsule-poi"), user, user);
            return false;
        }

        if (!_layout.TryFindObstacle(ground, centre, layout, out var obstacle))
            return true;

        LocId reason = obstacle.Kind switch
        {
            TileLayoutObstacleKind.Grid => "sunrise-shelters-capsule-hull",
            TileLayoutObstacleKind.Mob => "sunrise-shelters-capsule-mob",
            _ => "sunrise-shelters-capsule-structure",
        };

        _popup.PopupCoordinates(Loc.GetString(reason), _map.GridTileToLocal(gridUid, grid, obstacle.Tile), user);
        return false;
    }

    /// <summary>
    /// Задевает ли постройка площадку точки интереса, от которой ещё что-то осталось.
    /// </summary>
    private bool IsNearPoi(EntityUid ground, Box2 bounds)
    {
        if (!_planet.TryGetPlanet(ground, out var planet))
            return false;

        foreach (var poi in planet.Comp.Pois)
        {
            var centre = poi.Tile + Vector2Helpers.Half;
            var distance = (bounds.ClosestPoint(centre) - centre).Length();
            if (distance < ProtoMan.Index(poi.Prototype).Radius && IsStanding(poi))
                return true;
        }

        return false;
    }

    private bool IsStanding(PlanetPoi poi)
    {
        foreach (var uid in poi.Entities)
        {
            if (!TerminatingOrDeleted(uid))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Сдвигает вещи с будущих стен под ноги владельцу, иначе их оттуда уже не достать.
    /// </summary>
    private void SweepItems(Entity<MapGridComponent> ground, Vector2i centre, TileLayoutPrototype layout)
    {
        var inside = _map.GridTileToLocal(ground.Owner, ground.Comp, centre);

        foreach (var tile in _layout.GetSolidTiles(layout, centre))
        {
            _items.Clear();
            _lookup.GetLocalEntitiesIntersecting(
                ground.Owner,
                tile,
                _items,
                flags: LookupFlags.Uncontained,
                gridComp: ground.Comp);

            foreach (var item in _items)
            {
                if (!Transform(item).Anchored)
                    _transform.SetCoordinates(item, inside);
            }
        }
    }
}
