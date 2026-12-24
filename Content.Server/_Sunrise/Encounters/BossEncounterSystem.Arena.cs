using Content.Server._Sunrise.TileAttacks;
using Content.Shared.Mobs.Components;
using Content.Shared.Vehicle.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Encounters;

public sealed partial class BossEncounterSystem
{
    // На сколько тайлов от нужного места искать свободное.
    private const int FreeTileSearchRadius = 6;

    /// <summary>
    /// Ищет на арене ближайший к точке тайл, где босс поместится. Чужие сетки свободным местом не считаются.
    /// </summary>
    /// <param name="boss">Кого надо разместить.</param>
    /// <param name="wanted">Где его хотят видеть.</param>
    /// <param name="place">Середина найденного тайла.</param>
    /// <param name="clearance">Сколько тайлов вокруг тоже должны быть свободны.</param>
    /// <param name="ignored">Что не мешает, например порода, которую разрушит посадка.</param>
    public bool TryFindFreeTile(
        Entity<BossEncounterComponent> boss,
        MapCoordinates wanted,
        out EntityCoordinates place,
        int clearance = 0,
        EntityWhitelist? ignored = null)
    {
        place = default;

        var home = GetHome(boss);
        if (_transform.GetGrid(home) is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp))
            return false;

        var middle = _transform.ToMapCoordinates(home);
        if (wanted.MapId != middle.MapId)
            return false;

        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        var centre = _map.TileIndicesFor(grid, wanted);

        for (var radius = 0; radius <= FreeTileSearchRadius; radius++)
        {
            var best = float.MaxValue;
            foreach (var tile in TileAttackSystem.GetRing(centre, radius))
            {
                var distance = (tile - centre).LengthSquared;
                if (distance >= best || !IsFree(boss, grid, middle, tile, clearance, ignored))
                    continue;

                best = distance;
                place = _map.GridTileToLocal(grid, grid.Comp, tile);
            }

            if (best < float.MaxValue)
                return true;
        }

        return false;
    }

    private bool IsFree(
        Entity<BossEncounterComponent> boss,
        Entity<MapGridComponent> grid,
        MapCoordinates middle,
        Vector2i tile,
        int clearance,
        EntityWhitelist? ignored)
    {
        if (!GetTilePosition(grid, middle.MapId, tile).InRange(middle, boss.Comp.Radius))
            return false;

        for (var x = -clearance; x <= clearance; x++)
        {
            for (var y = -clearance; y <= clearance; y++)
            {
                if (!IsTileFree(boss, grid, middle.MapId, tile + new Vector2i(x, y), ignored))
                    return false;
            }
        }

        return true;
    }

    private bool IsTileFree(
        EntityUid boss,
        Entity<MapGridComponent> grid,
        MapId mapId,
        Vector2i tile,
        EntityWhitelist? ignored)
    {
        if (!_map.TryGetTile(grid.Comp, tile, out var data) || data.IsEmpty)
            return false;

        // Поверх планеты может стоять станция или шаттл.
        if (!_map.TryFindGridAt(GetTilePosition(grid, mapId, tile), out var top, out _) || top != grid.Owner)
            return false;

        if (!_physicsQuery.TryComp(boss, out var body))
            return true;

        foreach (var uid in _map.GetAnchoredEntities(grid, tile))
        {
            if (_physicsQuery.TryComp(uid, out var other) &&
                other.CanCollide &&
                other.Hard &&
                (body.CollisionMask & other.CollisionLayer) != 0 &&
                !_whitelist.IsWhitelistPass(ignored, uid))
                return false;
        }

        return true;
    }

    private MapCoordinates GetTilePosition(Entity<MapGridComponent> grid, MapId mapId, Vector2i tile)
    {
        return new MapCoordinates(_map.GridTileToWorldPos(grid, grid.Comp, tile), mapId);
    }

    /// <summary>
    /// Середина арены. Спящего босса можно передвинуть, поэтому до боя арена следует за ним.
    /// </summary>
    private EntityCoordinates GetHome(Entity<BossEncounterComponent> ent)
    {
        return ent.Comp.State != BossEncounterState.Dormant && _transform.IsValid(ent.Comp.Home)
            ? ent.Comp.Home
            : Transform(ent).Coordinates;
    }

    private void RefreshTargets(Entity<BossEncounterComponent> ent)
    {
        ent.Comp.Targets.Clear();

        var home = GetHome(ent);
        var middle = _transform.ToMapCoordinates(home, false);
        if (middle.MapId == MapId.Nullspace)
            return;

        var grid = _transform.GetGrid(home);
        var query = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var mobState, out var xform))
        {
            if (uid == ent.Owner || !_mobState.IsAlive(uid, mobState))
                continue;

            if (ent.Comp.HomeGridOnly && xform.GridUid != grid)
                continue;

            // Участник боя ранит босса и из-за края арены, поэтому и там остаётся целью.
            var radius = ent.Comp.Radius;
            if (ent.Comp.Participants.ContainsKey(uid))
                radius += ent.Comp.OutsideMargin;

            if (_transform.GetMapCoordinates(uid, xform).InRange(middle, radius) && GetExposedBody(uid) != null)
                ent.Comp.Targets.Add(uid);
        }
    }

    private bool IsAnyoneClose(Entity<BossEncounterComponent> ent)
    {
        var position = _transform.GetMapCoordinates(ent);
        foreach (var target in ent.Comp.Targets)
        {
            if (_transform.GetMapCoordinates(target).InRange(position, ent.Comp.WakeRadius))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Можно ли ранить босса с этого места: он должен доставать до обидчика в ответ.
    /// </summary>
    private bool CanBeHurtBy(Entity<BossEncounterComponent> ent, EntityUid origin)
    {
        // Источником урона бывает и вещь в чьей-то руке, а она не прячется.
        if (HasComp<MobStateComponent>(origin) && GetExposedBody(origin) == null)
            return false;

        return IsNearArena(ent, origin) &&
               (!ent.Comp.HomeGridOnly || Transform(origin).GridUid == _transform.GetGrid(GetHome(ent)));
    }

    /// <summary>
    /// Кого бить, чтобы достать моба: его самого или машину, которую он ведёт изнутри.
    /// Пусто, если он спрятался и никакая атака до него не дойдёт.
    /// </summary>
    private EntityUid? GetExposedBody(EntityUid mob)
    {
        if (!_container.TryGetOuterContainer(mob, Transform(mob), out var shelter))
            return mob;

        // Картонной коробкой тоже управляют изнутри, но атаки бьют только мобов.
        return TryComp<VehicleOperatorComponent>(mob, out var driver) &&
               driver.Vehicle == shelter.Owner &&
               HasComp<MobStateComponent>(shelter.Owner)
            ? shelter.Owner
            : null;
    }

    /// <summary>
    /// Стоит ли сущность на арене или у самого её края.
    /// </summary>
    private bool IsNearArena(Entity<BossEncounterComponent> ent, EntityUid uid)
    {
        var middle = _transform.ToMapCoordinates(GetHome(ent), false);
        return _transform.GetMapCoordinates(uid).InRange(middle, ent.Comp.Radius + ent.Comp.OutsideMargin);
    }

    /// <summary>
    /// ИИ ведёт босса за целью и про арену не знает, поэтому за её край босса возвращает эта проверка.
    /// </summary>
    private void KeepInArena(Entity<BossEncounterComponent> ent)
    {
        // В полёте босс вправе оказаться и над чужой сеткой.
        if (_moves.IsPhased(ent))
            return;

        var strayed = ent.Comp.HomeGridOnly && Transform(ent).GridUid != _transform.GetGrid(GetHome(ent));
        if (!strayed && IsNearArena(ent, ent))
            return;

        if (TryFindFreeTile(ent, _transform.GetMapCoordinates(ent), out var place))
            Teleport(ent, place);
        else
            MoveHome(ent);
    }

    private void MoveHome(Entity<BossEncounterComponent> ent)
    {
        var home = GetHome(ent);
        Teleport(ent, TryFindFreeTile(ent, _transform.ToMapCoordinates(home), out var place) ? place : home);
    }

    private void Teleport(Entity<BossEncounterComponent> ent, EntityCoordinates place)
    {
        if (ent.Comp.ReturnEffect is { } effect)
        {
            SpawnAtPosition(effect, Transform(ent).Coordinates);
            SpawnAtPosition(effect, place);
        }

        _transform.SetCoordinates(ent, place);
    }
}
