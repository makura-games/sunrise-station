using Content.Server._Sunrise.Planets.Components;
using Content.Server.Parallax;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Planets;

/// <summary>
/// Держит в порядке землю на картах с биомом: затягивает дыры и убирает рельеф из-под нового корпуса.
/// </summary>
public sealed partial class PlanetGroundSystem : EntitySystem
{
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<BiomeComponent> _biomeQuery = default!;

    /// <summary>
    /// Отступ от краёв тайла корпуса, чтобы погрешность координат не задевала соседние клетки земли.
    /// </summary>
    private const float HullTileMargin = 0.05f;

    private readonly List<(Vector2i Index, Tile Tile)> _tiles = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        if (Transform(args.Entity).MapUid is not { } mapUid ||
            !_biomeQuery.TryComp(mapUid, out var biome) ||
            Paused(mapUid))
        {
            return;
        }

        // Событие приходит и на каждую загрузку чанка, а менять тайлы внутри него нельзя. Поэтому здесь только отбор.
        if (args.Entity.Owner == mapUid)
            QueueHoles((mapUid, biome), args.Changes);
        else
            QueueCovered(mapUid, args.Entity, args.Changes);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<PlanetGroundComponent, BiomeComponent, MapGridComponent>();
        while (query.MoveNext(out var uid, out var ground, out var biome, out var grid))
        {
            var map = new Entity<BiomeComponent, MapGridComponent>(uid, biome, grid);

            foreach (var area in ground.Covered)
            {
                ClearArea(map, area);
            }

            ground.Covered.Clear();

            if (ground.Holes.Count > 0 && ground.NextRestore <= _timing.CurTime)
                RestoreHoles(map, ground);
        }
    }

    /// <summary>
    /// Оставляет на участке карты голую землю: убирает скалы, лаву и растительность биома и не даёт им появиться снова.
    /// </summary>
    public void ClearArea(Entity<BiomeComponent, MapGridComponent> map, Box2 area)
    {
        // Все тайлы ставятся разом: поодиночке каждый поднял бы своё событие.
        _tiles.Clear();
        _biome.ReserveTiles(map, area, _tiles, map.Comp1, map.Comp2);

        foreach (var tile in _map.GetLocalTilesIntersecting(map, map.Comp2, area, ignoreEmpty: false))
        {
            _biome.ReserveArea(map, tile.GridIndices, 0);
        }
    }

    private void QueueHoles(Entity<BiomeComponent> map, TileChangedEntry[] changes)
    {
        foreach (var change in changes)
        {
            if (change.OldTile.IsEmpty || !change.NewTile.IsEmpty || !IsLoaded(map, change.GridIndices))
                continue;

            var ground = EnsureComp<PlanetGroundComponent>(map);
            if (ground.Holes.Count == 0)
                ground.NextRestore = _timing.CurTime + ground.RestoreDelay;

            ground.Holes.Add(change.GridIndices);
        }
    }

    private void QueueCovered(EntityUid map, Entity<MapGridComponent> hull, TileChangedEntry[] changes)
    {
        foreach (var change in changes)
        {
            if (!change.OldTile.IsEmpty || change.NewTile.IsEmpty)
                continue;

            var tile = _lookup.GetLocalBounds(change.GridIndices, hull.Comp.TileSize).Enlarged(-HullTileMargin);
            EnsureComp<PlanetGroundComponent>(map).Covered.Add(_transform.GetWorldMatrix(hull).TransformBox(tile));
        }
    }

    private void RestoreHoles(Entity<BiomeComponent, MapGridComponent> map, PlanetGroundComponent ground)
    {
        ground.NextRestore = _timing.CurTime + ground.RestoreDelay;

        foreach (var cell in ground.Holes)
        {
            // Дыра в выгруженном чанке ждёт, пока он загрузится снова.
            if (!IsLoaded(map, cell))
                continue;

            ground.Holes.Remove(cell);

            // Крыша разрушенного укрытия иначе осталась бы висеть над голой землёй.
            if (_biome.TryRestoreTile(map, cell))
                _roof.SetRoof((map.Owner, map.Comp2, null), cell, false);
        }
    }

    /// <summary>
    /// При выгрузке чанк перестаёт числиться загруженным раньше, чем пустеет, поэтому она за дыры не считается.
    /// </summary>
    private bool IsLoaded(Entity<BiomeComponent> map, Vector2i cell)
    {
        return _biome.IsAreaLoaded(map, new Box2i(cell, cell + Vector2i.One));
    }
}
