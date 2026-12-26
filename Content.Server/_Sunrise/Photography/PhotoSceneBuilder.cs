using Content.Shared._Sunrise.Footprints;
using Content.Shared.Silicons.Borgs.Components;
using System.Linq;
using Robust.Shared.ComponentTrees;
using Robust.Server.GameObjects;
using Content.Shared.Body;
using Content.Shared.Damage.Components;
using Content.Shared.Decals;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Parallax;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Standing;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.GameStates;
using Robust.Shared.Timing;
using Content.Shared.Stacks;
using Content.Shared.Mobs.Components;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared._Sunrise.Antags.Abductor;
using Content.Shared._Sunrise.Humanoid;
using Content.Shared._Sunrise.Photography;
using Content.Shared.Buckle.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Sprite;
using Content.Shared.Wall;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Sunrise.Photography;

/// <summary>
/// Копирует только открытые визуальные признаки участка карты в пределах текущего тика.
/// </summary>
public sealed partial class PhotoSceneBuilder : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private PhotoVisibilitySystem _visibility = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedDecalSystem _decals = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedRoofSystem _roofs = default!;
    [Dependency] private SharedPointLightSystem _pointLights = default!;
    [Dependency] private SharedLightTreeSystem _lights = default!;
    [Dependency] private OccluderSystem _occluders = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    private readonly record struct Camera(Vector2 Center, Angle Angle)
    {
        public Vector2 Local(Vector2 world) => (-Angle).RotateVec(world - Center);
        public Vector2 World(Vector2 local) => Center + Angle.RotateVec(local);
        public Box2Rotated Bounds(int side) => new(new Box2(Center, Center).Enlarged(side / 2f), Angle, Center);

        public ushort Bit(Vector2 world)
        {
            var point = Local(world) + new Vector2(PhotoSnapshot.Side / 2f);
            var x = (int) MathF.Floor(point.X);
            var y = (int) MathF.Floor(point.Y);
            return x is >= 0 and < PhotoSnapshot.Side && y is >= 0 and < PhotoSnapshot.Side
                ? (ushort) (1 << ((PhotoSnapshot.Side - 1 - y) * PhotoSnapshot.Side + x))
                : (ushort) 0;
        }

        // При плавном смещении камеры стена может перекрывать несколько ячеек маски.
        public ushort SurfaceMask(Vector2 world, Angle gridRotation)
        {
            var relative = gridRotation - Angle;
            var axis = Vector2.Abs(relative.RotateVec(Vector2.UnitX));
            var limit = (1 + axis.X + axis.Y) * 0.5f - 0.0001f;
            var center = Local(world);
            ushort mask = 0;
            for (var y = -1; y <= 1; y++)
            for (var x = -1; x <= 1; x++)
            {
                var delta = center - new Vector2(x, y);
                var gridDelta = Vector2.Abs((-relative).RotateVec(delta));
                if (MathF.Abs(delta.X) < limit && MathF.Abs(delta.Y) < limit &&
                    gridDelta.X < limit && gridDelta.Y < limit)
                    mask |= (ushort) (1 << ((1 - y) * PhotoSnapshot.Side + x + 1));
            }

            return mask;
        }
    }

    private readonly record struct GridSpace(int Index, Vector2i Start);

    private sealed record AiView(EntityUid Eye, EntityUid Grid, HashSet<Vector2i> Tiles, Vector2 FlashPosition);

    private readonly record struct SceneEntry(PhotoLayer Layer, EntityUid Uid, EntityUid VisualUid, EntityUid? PoseUid = null);

    private bool TryGetBuckleHost(EntityUid uid, TransformComponent transform, out EntityUid strap, out EntityUid host)
    {
        strap = default;
        host = default;
        if (!TryComp<BuckleComponent>(uid, out var buckle) || !buckle.Buckled ||
            buckle.BuckledTo is not { } target || transform.ParentUid != target ||
            _containers.IsEntityInContainer(uid) || _containers.IsEntityInContainer(target))
            return false;

        strap = target;
        host = Transform(target).ParentUid;
        return true;
    }

    private bool HasPublicHost(EntityUid uid, TransformComponent transform, EntityUid map, EntityUid? grid)
    {
        var target = grid ?? map;
        if (transform.ParentUid == target)
            return true;

        return TryGetBuckleHost(uid, transform, out _, out var host) && host == target;
    }

    internal bool TryBuildAi(EntityUid eye, EntityUid grid, EntityUid source, HashSet<Vector2i> tiles, Angle angle,
        bool flash, [NotNullWhen(true)] out PhotoSnapshot? result)
    {
        var view = new AiView(eye, grid, tiles, _transform.GetWorldPosition(source));
        return TryBuildFrame(eye, _transform.GetWorldPosition(eye), angle, out result, flash, view);
    }

    public bool TryBuild(EntityUid viewer, Vector2 center, Angle angle,
        [NotNullWhen(true)] out PhotoSnapshot? result, bool flash = false) =>
        TryBuildFrame(viewer, center, angle, out result, flash, null);

    private bool TryBuildFrame(EntityUid viewer, Vector2 center, Angle angle,
        [NotNullWhen(true)] out PhotoSnapshot? result, bool flash, AiView? ai)
    {
        result = null;
        var viewerTransform = Transform(viewer);
        if (viewerTransform.MapUid is not { } map ||
            ai == null && (!HasPublicHost(viewer, viewerTransform, map, viewerTransform.GridUid) || !_visibility.CanSee(viewer)))
            return false;

        var lighting = Comp<MapComponent>(map).LightingEnabled;
        // Изменение CVar после запуска не создаёт дерево. Проверяем его до создания вспышки.
        if (lighting && (!_lights.IsAvailable || !HasComp<LightTreeComponent>(map)))
            return false;

        _occluders.UpdateTreePositions();
        var origin = _transform.GetMapCoordinates(viewer);
        if (!flash || !lighting)
            return TryBuildScene(map, origin, center, angle, ai, out result);

        // Источник без спрайта участвует и в отборе видимых объектов, и в сохранении света.
        // Удаляем его в том же тике, в том числе при отказе по лимитам кадра.
        var source = Spawn(null, new MapCoordinates(ai?.FlashPosition ?? center, origin.MapId));
        try
        {
            var light = _pointLights.EnsureLight(source);
            _pointLights.SetRadius(source, ai == null ? 4f : 10f, light);
            _pointLights.SetEnergy(source, ai == null ? 2f : 5f, light);
            _pointLights.SetCastShadows(source, true, light);
            _pointLights.SetEnabled(source, true, light);
            _lights.UpdateTreePositions();
            return TryBuildScene(map, origin, center, angle, ai, out result);
        }
        finally
        {
            // Сначала исключаем свет из дерева, пока у источника ещё есть Transform.
            _pointLights.SetEnabled(source, false);
            _lights.UpdateTreePositions();
            Del(source);
        }
    }

    private bool TryBuildScene(EntityUid map, MapCoordinates origin, Vector2 center, Angle angle, AiView? ai,
        [NotNullWhen(true)] out PhotoSnapshot? result)
    {
        result = null;
        var camera = new Camera(center, angle);
        // Проверяем видимость до дальнего края кадра и его служебного кольца.
        var centerDistance = Vector2.Distance(origin.Position, center);
        var frameRange = centerDistance + PhotoSnapshot.Side / MathF.Sqrt(2);
        var captureRange = centerDistance + PhotoSnapshot.CaptureSide / MathF.Sqrt(2) + 1;
        var bounds = camera.Bounds(PhotoSnapshot.CaptureSide);
        var candidates = _lookup.GetEntitiesIntersecting(origin.MapId, bounds, LookupFlags.Uncontained);
        var maxCandidates = _cfg.GetCVar(SunriseCCVars.PhotoCandidates);
        if (candidates.Count > maxCandidates)
            return false;

        var maxLayers = Math.Min(PhotoSnapshot.MaxLayers, _cfg.GetCVar(SunriseCCVars.PhotoLayers));
        var tiles = new List<PhotoTile>();
        var decals = new List<PhotoDecal>();
        var layers = new List<SceneEntry>();
        var grids = new List<PhotoGrid>();
        var spaces = new Dictionary<EntityUid, GridSpace>();
        var visibleTiles = new HashSet<(EntityUid Grid, Vector2i Cell)>();
        var dimFloors = new HashSet<(EntityUid Grid, Vector2i Cell)>();
        var litTiles = new HashSet<(EntityUid Grid, Vector2i Cell)>();
        var surfaceTiles = new HashSet<(EntityUid Grid, Vector2i Cell)>();
        var intersecting = new List<Entity<MapGridComponent>>();
        _map.FindGridsIntersecting(origin.MapId, bounds, ref intersecting, approx: true);
        if (intersecting.Count > maxCandidates)
            return false;

        // Маска относится только к видимым пикселям 3×3. Кольцо вокруг них
        // нужно для краёв спрайтов, сглаживания и освещения.
        ushort mask = 0;
        for (var y = -1; y <= 1; y++)
        for (var x = -1; x <= 1; x++)
        {
            var point = camera.World(new Vector2(x, y));
            if (ai != null
                ? ai.Tiles.Contains(_map.WorldToTile(ai.Grid, Comp<MapGridComponent>(ai.Grid), point))
                : _visibility.Visible(origin, new MapCoordinates(point, origin.MapId), range: frameRange))
                mask |= camera.Bit(point);
        }

        foreach (var grid in intersecting)
        {
            if (grid.Comp.TileSize != 1 || grid.Owner == map || ai != null && grid.Owner != ai.Grid)
                continue;

            var localCenter = Vector2.Transform(center, _transform.GetInvWorldMatrix(grid.Owner));
            var start = new Vector2i((int) MathF.Floor(localCenter.X) - 1, (int) MathF.Floor(localCenter.Y) - 1);
            var offset = _transform.ToMapCoordinates(new EntityCoordinates(grid.Owner, (Vector2) start));
            var gridRotation = _transform.GetWorldRotation(grid.Owner);
            var rotation = gridRotation - angle;
            var space = new GridSpace(grids.Count, start);
            spaces.Add(grid.Owner, space);
            grids.Add(new PhotoGrid(camera.Local(offset.Position) + new Vector2(1.5f), (float) rotation.Theta));

            var extent = rotation.RotateVec(Vector2.UnitX);
            var projected = MathF.Abs(extent.X) + MathF.Abs(extent.Y);
            const float half = PhotoSnapshot.CaptureSide / 2f;
            var tileEnumerator = _map.GetTilesIntersecting(grid.Owner, grid.Comp, bounds);
            while (tileEnumerator.MoveNext(out var tile))
            {
                var cell = tile.GridIndices;
                var point = _transform.ToMapCoordinates(new EntityCoordinates(grid.Owner, (Vector2) cell + new Vector2(0.5f)));
                // Проверяем пересечение по осям обеих систем, включая частичные тайлы повёрнутых гридов.
                var fromCenter = Vector2.Abs((Vector2) cell + new Vector2(0.5f) - localCenter);
                var relative = Vector2.Abs(camera.Local(point.Position));
                if (MathF.Max(relative.X, relative.Y) >= half + projected * 0.5f - 0.0001f ||
                    MathF.Max(fromCenter.X, fromCenter.Y) >= half * projected + 0.5f - 0.0001f ||
                    ai != null && !ai.Tiles.Contains(cell))
                    continue;

                bool lit;
                if (ai != null)
                    lit = _visibility.IsLit(point);
                else if (!GeometryVisible(origin, point, gridRotation, captureRange, null, out lit))
                    continue;

                visibleTiles.Add((grid.Owner, cell));
                if (lit)
                    litTiles.Add((grid.Owner, cell));
                else
                    dimFloors.Add((grid.Owner, cell));
                AddTile(grid, cell, space, tiles);
                if (tiles.Count > maxLayers)
                    return false;
            }
        }

        var mounts = new List<((EntityUid Grid, Vector2i Cell) Tile, SceneEntry Entry)>();
        foreach (var uid in candidates)
        {
            var transform = Transform(uid);
            var parent = transform.ParentUid;
            var buckled = false;
            var onGrid = spaces.TryGetValue(parent, out var space);
            if (!onGrid && parent != map && TryGetBuckleHost(uid, transform, out _, out var host))
            {
                onGrid = spaces.TryGetValue(host, out space);
                if (onGrid || host == map)
                {
                    parent = host;
                    buckled = true;
                }
            }

            if ((!onGrid && parent != map) || !_visibility.IsPublic(uid) || HasComp<MapGridComponent>(uid))
                continue;

            var visualUid = uid;
            EntityUid? poseUid = null;
            if (TryComp<AbductorDisguisedComponent>(uid, out var disguised) &&
                Exists(disguised.Projection) &&
                Exists(disguised.Snapshot))
            {
                // Снимаем именно проекцию внешности, а позу и содержимое рук берём у носителя.
                visualUid = disguised.Snapshot;
                poseUid = uid;
            }

            var point = _transform.GetMapCoordinates(uid);
            var relative = camera.Local(point.Position);
            if (MathF.Max(MathF.Abs(relative.X), MathF.Abs(relative.Y)) >= PhotoSnapshot.CaptureSide / 2f ||
                _visibility.VisiblePrototype(visualUid) is not { } prototype || !HasSprite(prototype))
                continue;

            var door = CompOrNull<DoorComponent>(uid);
            var structure = HasComp<WallComponent>(uid) || door?.State == DoorState.Closed;
            var surface = structure ||
                          TryComp<OccluderComponent>(uid, out var occluder) && occluder.Enabled;
            var gridLocal = buckled && onGrid
                ? Vector2.Transform(point.Position, _transform.GetInvWorldMatrix(parent))
                : transform.LocalPosition;
            var cell = new Vector2i((int) MathF.Floor(gridLocal.X), (int) MathF.Floor(gridLocal.Y));
            var mount = false;
            if (ai != null)
            {
                // Проверяем покрытие до записи прототипа, внешности и содержимого.
                if (uid == ai.Eye || !onGrid || !ai.Tiles.Contains(cell) ||
                    !structure && !_visibility.IsLit(point))
                    continue;
            }
            else if (surface && onGrid)
            {
                var gridRotation = _transform.GetWorldRotation(parent);
                if (!GeometryVisible(origin, point, gridRotation, captureRange, uid, out var lit))
                    continue;

                // Мобильная преграда в темноте передаётся только как тень через CaptureLighting.
                if (!lit && (!structure || !transform.Anchored))
                    continue;

                if (lit)
                {
                    mask |= camera.SurfaceMask(point.Position, gridRotation);
                    surfaceTiles.Add((parent, cell));
                    litTiles.Add((parent, cell));
                }

                if (visibleTiles.Add((parent, cell)))
                    AddTile((parent, Comp<MapGridComponent>(parent)), cell, space, tiles);
            }
            else if (onGrid && transform.Anchored && TryComp<WallMountComponent>(uid, out var mounted) &&
                     !_visibility.InSight(origin, point, range: captureRange))
            {
                // Проверяем направление так же, как WallMountVisibilityOverlay.
                // Освещённая опора может встретиться позже самого устройства.
                var facing = _transform.GetWorldRotation(uid) + mounted.Direction;
                var toward = Angle.FromWorldVec(origin.Position - point.Position);
                if (mounted.DirectionalVisibility && mounted.Arc < Math.Tau &&
                    Math.Abs(Angle.ShortestDistance(toward, facing)) >= mounted.Arc / 2)
                    continue;

                mount = true;
            }
            else
            {
                if (!_visibility.Visible(origin, point, surface ? uid : null, captureRange) ||
                    onGrid && !visibleTiles.Contains((parent, cell)))
                    continue;

                if (surface)
                    mask |= camera.Bit(point.Position);
            }

            var local = onGrid ? gridLocal - (Vector2) space.Start : relative + new Vector2(1.5f);
            var position = new Vector2(local.X - 0.5f, 2.5f - local.Y);
            var visual = door?.State switch
            {
                DoorState.Open => PhotoVisual.OpenDoor,
                DoorState.Closed => PhotoVisual.ClosedDoor,
                _ => PhotoVisual.Sprite,
            };
            var rotation = onGrid
                ? (buckled ? _transform.GetWorldRotation(uid) - _transform.GetWorldRotation(parent) : transform.LocalRotation)
                : _transform.GetWorldRotation(uid) - angle;
            var layer = new PhotoLayer(visual, position, Order: (byte) (surface ? 1 : 2),
                Prototype: prototype, Rotation: (float) rotation.Theta, Anchored: onGrid && !buckled && transform.Anchored,
                Grid: onGrid ? space.Index : -1);
            var entry = new SceneEntry(layer, uid, visualUid, poseUid);
            if (mount)
                mounts.Add(((parent, cell), entry));
            else
                layers.Add(entry);
            if (tiles.Count + layers.Count > maxLayers)
                return false;
        }

        if (mask == 0 || ai != null && !spaces.ContainsKey(ai.Grid))
            return false;

        foreach (var (tile, entry) in mounts)
        {
            if (surfaceTiles.Contains(tile))
                layers.Add(entry);
        }

        if (tiles.Count + layers.Count > maxLayers)
            return false;

        var markings = new List<(DecalIndex Index, Decal Decal)>();
        foreach (var (gridId, space) in spaces)
        {
            var localBounds = _transform.GetInvWorldMatrix(gridId).TransformBox(bounds);
            markings.Clear();
            foreach (var (index, decal) in _decals.GetDecalsIntersecting(gridId, localBounds.Translated(new Vector2(-0.5f))))
            {
                var point = decal.Coordinates + new Vector2(0.5f);
                var cell = new Vector2i((int) MathF.Floor(point.X), (int) MathF.Floor(point.Y));
                // Постоянная разметка следует за видимым полом даже в полумраке.
                // Для смываемых следов и закрытых граней сохраняем проверку освещения.
                if (!litTiles.Contains((gridId, cell)) && (decal.Cleanable || !dimFloors.Contains((gridId, cell))))
                    continue;

                markings.Add((index, decal));
                if (tiles.Count + layers.Count + decals.Count + markings.Count > maxLayers)
                    return false;
            }

            // DecalOverlay разрешает равные ZIndex по чанку и ID. В реплее границы
            // чанков смещаются, а клиент выдаёт ID в обратном порядке.
            foreach (var (_, decal) in markings.OrderBy(d => d.Decal.ZIndex)
                         .ThenBy(d => d.Index.Chunk.X)
                         .ThenBy(d => d.Index.Chunk.Y)
                         .ThenBy(d => d.Index.Id))
            {
                var copy = decal.WithCoordinates(decal.Coordinates - (Vector2) space.Start);
                copy.ZIndex = decals.Count;
                decals.Add(new PhotoDecal(space.Index, copy));
            }
        }

        layers.Sort(static (left, right) =>
        {
            var a = left.Layer;
            var b = right.Layer;
            var order = a.Order.CompareTo(b.Order);
            if (order != 0)
                return order;
            var y = a.Position.Y.CompareTo(b.Position.Y);
            if (y != 0)
                return y;
            var x = a.Position.X.CompareTo(b.Position.X);
            if (x != 0)
                return x;
            var visual = a.Visual.CompareTo(b.Visual);
            if (visual != 0)
                return visual;
            var id = string.CompareOrdinal(a.Prototype, b.Prototype);
            if (id != 0)
                return id;
            var rotation = a.Rotation.CompareTo(b.Rotation);
            if (rotation != 0)
                return rotation;
            return left.Uid.CompareTo(right.Uid);
        });
        var roots = layers.Count;
        for (var i = 0; i < roots; i++)
        {
            var entry = layers[i];
            var pose = entry.Layer;
            if (pose.Prototype != MetaData(entry.VisualUid).EntityPrototype?.ID)
                continue;
            foreach (var (child, container) in VisibleContents(entry.VisualUid, entry.PoseUid ?? entry.VisualUid))
            {
                if (_visibility.VisiblePrototype(child) is not { } proto)
                    continue;

                layers.Add(new SceneEntry(new PhotoLayer(PhotoVisual.Sprite, pose.Position, Prototype: proto,
                    ParentIndex: i, Container: container, Grid: pose.Grid), child, child));
                if (tiles.Count + layers.Count + decals.Count > maxLayers)
                    return false;
            }
        }

        var lighting = Comp<MapComponent>(map).LightingEnabled;
        var ambient = CompOrNull<MapLightComponent>(map)?.AmbientLightColor ?? MapLightComponent.DefaultColor;
        if (!CaptureLighting(origin, camera, lighting, layers, maxLayers - tiles.Count - decals.Count))
            return false;

        // Все ссылки между участниками кадра задаются индексами, без сетевых номеров раунда.
        var tick = _timing.CurTick;
        var entities = new EntityState[layers.Count];
        var poses = new List<PhotoLayer>(layers.Count);
        for (var i = 0; i < layers.Count; i++)
        {
            var entry = layers[i];
            entities[i] = CaptureState(entry.VisualUid, entry.Layer.Prototype, new NetEntity(i + 1), tick, entry.PoseUid);
            poses.Add(entry.Layer with { Prototype = null });
        }

        var frame = new GameState(GameTick.Zero, tick, 0, entities, Array.Empty<SessionState>(), Array.Empty<NetEntity>());
        result = new PhotoSnapshot(mask, tiles, poses, frame, decals, lighting, ambient, grids,
            CompOrNull<ParallaxComponent>(map)?.Parallax, camera.Local(origin.Position),
            ai?.Tiles.Select(tile => tile - spaces[ai.Grid].Start).ToArray());
        return true;
    }

    // Пол и стены задают границы карты даже в полумраке. Порог света применяется к
    // содержимому, смываемым следам и допуску кадра, иначе на месте тёмного пола виден параллакс.
    private bool GeometryVisible(MapCoordinates origin, MapCoordinates center, Angle rotation, float range,
        EntityUid? surface, out bool lit)
    {
        var seen = false;
        bool Check(Vector2 local)
        {
            var point = new MapCoordinates(center.Position + rotation.RotateVec(local), center.MapId);
            if (!_visibility.InSight(origin, point, surface, range))
                return false;

            seen = true;
            return _visibility.IsLit(point);
        }

        if (surface == null)
        {
            lit = Check(Vector2.Zero) || Check(new Vector2(-0.49f, -0.49f)) ||
                  Check(new Vector2(-0.49f, 0.49f)) || Check(new Vector2(0.49f, -0.49f)) ||
                  Check(new Vector2(0.49f, 0.49f));
            return seen;
        }

        // При взгляде вдоль стены луч к её центру пересекает соседнюю секцию.
        // Проверяем середину и края каждой обращённой к наблюдателю грани.
        bool Face(Vector2 normal, Vector2 tangent)
        {
            var middle = normal * 0.501f;
            return Check(middle) || Check(middle - tangent * 0.49f) || Check(middle + tangent * 0.49f);
        }

        var delta = (-rotation).RotateVec(origin.Position - center.Position);
        lit = MathF.Abs(delta.X) > 0.5f && Face(Vector2.UnitX * MathF.Sign(delta.X), Vector2.UnitY) ||
              MathF.Abs(delta.Y) > 0.5f && Face(Vector2.UnitY * MathF.Sign(delta.Y), Vector2.UnitX);
        if (seen || MathF.Abs(delta.X) <= 0.5f || MathF.Abs(delta.Y) <= 0.5f ||
            !HasComp<WallComponent>(surface.Value))
            return seen;

        // Во внутреннем углу обе грани закрыты соседними стенами. Проверяем общую
        // вершину со стороны наблюдателя. Для стыка нужен только спрайт стены,
        // поэтому эта проверка не открывает крепления и декали на закрытых гранях.
        var corner = new Vector2(MathF.Sign(delta.X), MathF.Sign(delta.Y)) * 0.501f;
        var vertex = new MapCoordinates(center.Position + rotation.RotateVec(corner), center.MapId);
        return _visibility.InSight(origin, vertex, range: range);
    }

    private void AddTile(Entity<MapGridComponent> grid, Vector2i cell, GridSpace space, List<PhotoTile> tiles)
    {
        var tile = _map.GetTileRef(grid.Owner, grid.Comp, cell).Tile;
        if (tile.IsEmpty)
            return;
        var roof = CompOrNull<ImplicitRoofComponent>(grid.Owner)?.Color;
        if (roof == null && TryComp<RoofComponent>(grid.Owner, out var explicitRoof))
            roof = _roofs.GetColor((grid.Owner, grid.Comp, explicitRoof), cell);
        var local = cell - space.Start;
        tiles.Add(new PhotoTile(_tiles[tile.TypeId].ID, new Vector2(local.X, 2 - local.Y),
            tile.Variant, tile.RotationMirroring, roof, space.Index));
    }

    private EntityState CaptureState(EntityUid uid, string? prototype, NetEntity id, GameTick tick, EntityUid? poseUid = null)
    {
        var changes = new List<ComponentChange>();
        void CaptureFrom<T>(EntityUid source) where T : Component, new()
        {
            if (!TryComp<T>(source, out var component) || !component.NetSyncEnabled)
                return;

            var state = EntityManager.GetComponentState(EntityManager.EventBus, component, null, GameTick.Zero);
            if (state == null)
                return;

            // Ссылка на действие выбора шасси относится к живому миру и не нужна для спрайта.
            if (state is BorgSwitchableTypeComponent.BorgSwitchableTypeComponent_AutoState chassis)
                chassis.SelectTypeAction = null;

            // Следы дополняются с каждым шагом, а снимок должен остаться прежним.
            if (state is FootprintComponent.FootprintComponent_AutoState footprint)
                footprint.Marks = new List<FootprintMark>(footprint.Marks);

            // В произвольном Appearance могут быть ссылки на другие сущности, имена и содержимое интерфейсов.
            if (state is AppearanceComponentState appearance)
                state = CaptureAppearance(appearance);

            if (state is DamageableComponentState damage)
            {
                if (prototype == null || CaptureDamageVisuals(prototype, damage.Damage) is not { } visual)
                    return;
                state = new DamageableComponentState(visual, null, damage.Displacement);
            }

            changes.Add(new ComponentChange(_factory.GetRegistration<T>().NetID!.Value, state, tick));
        }

        void Capture<T>() where T : Component, new() => CaptureFrom<T>(uid);

        changes.Add(new ComponentChange(_factory.GetRegistration<MetaDataComponent>().NetID!.Value,
            new MetaDataComponentState(null, null, prototype, null), tick));
        Capture<PointLightComponent>();
        Capture<OccluderComponent>();
        if (prototype != null && prototype == MetaData(uid).EntityPrototype?.ID)
        {
            var poseSource = poseUid ?? uid;
            // Полные состояния без дельт. Контейнеры и родители восстанавливаются отдельно,
            // чтобы обработчики реплея никогда не разрешали ссылки в сетевом мире раунда.
            Capture<AppearanceComponent>();
            Capture<DamageableComponent>();
            Capture<FootprintComponent>();
            Capture<BorgSwitchableTypeComponent>();
            Capture<WallMountComponent>();
            Capture<HumanoidProfileComponent>();
            Capture<SunriseHumanoidProfileComponent>();
            Capture<SunriseHumanoidBaseLayersComponent>();
            Capture<ScaleVisualsComponent>();
            Capture<VisualOrganComponent>();
            Capture<VisualOrganMarkingsComponent>();
            Capture<HideableHumanoidLayersComponent>();
            Capture<InventoryComponent>();
            CaptureFrom<HandsComponent>(poseSource);
            Capture<ClothingComponent>();
            Capture<ItemComponent>();
            CaptureFrom<StandingStateComponent>(poseSource);
            CaptureFrom<MobStateComponent>(poseSource);
            Capture<StackComponent>();
            if (TryComp<DoorComponent>(uid, out var door) && door.CurrentlyCrushing.Count == 0)
                Capture<DoorComponent>();
        }

        return new EntityState(id, changes.ToArray(), tick);
    }

    private IEnumerable<(EntityUid, string)> VisibleContents(EntityUid uid, EntityUid handSource)
    {
        if (HasComp<BodyComponent>(uid))
        {
            foreach (var organ in _body.EnumerateOrgans<VisualOrganComponent>(uid))
                yield return (organ.Owner, BodyComponent.ContainerID);
        }

        if (TryComp<InventoryComponent>(uid, out var inventory))
        {
            foreach (var slot in inventory.Slots)
            {
                if ((slot.SlotFlags & (SlotFlags.POCKET | SlotFlags.PREVENTEQUIP)) == 0 &&
                    _inventory.TryGetSlotEntity(uid, slot.Name, out var item) &&
                    _visibility.IsPublic(item.Value) && HasComp<ClothingComponent>(item.Value))
                    yield return (item.Value, slot.Name);
            }
        }

        if (!TryComp<HandsComponent>(handSource, out var hands) || !hands.ShowInHands)
            yield break;

        foreach (var name in hands.Hands.Keys)
        {
            if (_hands.TryGetHeldItem((handSource, hands), name, out var item, hideVirtualItems: true) &&
                _visibility.IsPublic(item.Value))
                yield return (item.Value, name);
        }
    }

    private bool CaptureLighting(MapCoordinates origin, Camera camera, bool lighting, List<SceneEntry> layers, int limit)
    {
        var captured = layers.Select(entry => entry.Uid).ToHashSet();
        var world = camera.Bounds(PhotoSnapshot.Side).CalcBoundingBox();
        // Препятствия между фотографом и кадром нужны для FOV даже вне радиуса источников света.
        var mapId = origin.MapId;
        var shadowBounds = world.Union(new Box2(origin.Position, origin.Position));
        bool Include(EntityUid uid)
        {
            if (!captured.Add(uid))
                return true;

            var local = camera.Local(_transform.GetWorldPosition(uid)) + new Vector2(1.5f);
            var angle = _transform.GetWorldRotation(uid) - camera.Angle;
            // За рамкой оставляем только геометрию света и тени, без прототипа или внешности.
            layers.Add(new SceneEntry(new PhotoLayer(PhotoVisual.Sprite, new Vector2(local.X - 0.5f, 2.5f - local.Y),
                Rotation: (float) angle.Theta), uid, uid));
            return layers.Count <= limit;
        }

        if (lighting)
        {
            bool ReachesFrame(Vector2 point, EntityUid lamp)
            {
                if (Vector2.DistanceSquared(point, camera.Center) > PhotoAim.MaxDistance * PhotoAim.MaxDistance)
                    return false;

                var target = new MapCoordinates(point, mapId);
                bool VisibleFrom(Vector2 offset) =>
                    _visibility.InSight(new MapCoordinates(camera.World(offset), mapId), target, lamp, PhotoAim.MaxDistance + PhotoSnapshot.Side);

                // Преграда в центре не исключает свет на краях кадра.
                const float edge = (PhotoSnapshot.Side - 1) / 2f;
                return VisibleFrom(Vector2.Zero) || VisibleFrom(new Vector2(edge, edge)) ||
                       VisibleFrom(new Vector2(-edge, edge)) || VisibleFrom(new Vector2(edge, -edge)) ||
                       VisibleFrom(new Vector2(-edge, -edge));
            }

            foreach (var entry in _lights.QueryAabb(mapId, world, false))
            {
                var light = entry.Component;
                if (!light.Enabled || light.ContainerOccluded)
                    continue;

                var point = _transform.GetWorldPosition(entry.Uid) + _transform.GetWorldRotation(entry.Uid).RotateVec(light.Offset);
                if ((point - Vector2.Clamp(point, world.BottomLeft, world.TopRight)).LengthSquared() > light.Radius * light.Radius)
                    continue;
                // Лампа может освещать кадр из-за угла или за пределами дальности фотографа.
                if (!world.Contains(point) && !ReachesFrame(point, entry.Uid))
                    continue;

                if (!Include(entry.Uid))
                    return false;
                if (light.CastShadows)
                    shadowBounds = shadowBounds.Union(new Box2(point, point));
            }
        }

        foreach (var entry in _occluders.QueryAabb(mapId, shadowBounds, false))
        {
            if (entry.Component.Enabled && !Include(entry.Uid))
                return false;
        }
        return true;
    }

    // На сервере Sprite не регистрируется как компонент.
    // Игнорируемые компоненты могут остаться только в описании родителя.
    private MappingDataNode? VisualMapping(string id, string componentName, string? field = null)
    {
        if (!_prototypes.TryGetMapping<EntityPrototype>(id, out var mapping))
            return null;

        if (mapping.TryGet<SequenceDataNode>("components", out var components))
        {
            foreach (var node in components)
            {
                if (node is MappingDataNode component && component.TryGet<ValueDataNode>("type", out var type) &&
                    type.Value == componentName && (field == null || component.ContainsKey(field)))
                    return component;
            }
        }

        if (mapping.TryGet<ValueDataNode>("parent", out var single))
            return VisualMapping(single.Value, componentName, field);

        if (mapping.TryGet<SequenceDataNode>("parent", out var parents))
        {
            foreach (var parent in parents)
            {
                if (parent is ValueDataNode value && VisualMapping(value.Value, componentName, field) is { } inherited)
                    return inherited;
            }
        }

        return null;
    }

    private bool HasSprite(string id)
    {
        var sprite = VisualMapping(id, "Sprite");
        return sprite != null && (!sprite.TryGet<ValueDataNode>("visible", out var visible) ||
                                  !bool.TryParse(visible.Value, out var enabled) || enabled);
    }
}
