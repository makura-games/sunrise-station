using Content.Shared.Buckle.Components;
using Robust.Shared.Containers;
using Robust.Shared.ComponentTrees;
using Content.Shared.Decals;
using Content.Shared.Parallax;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.Timing;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared._Sunrise.Photography;
using Content.Shared.Doors.Components;
using Content.Shared.Wall;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Sunrise.Photography;

/// <summary>
/// Копирует только открытые визуальные признаки участка карты в пределах текущего тика.
/// </summary>
public sealed partial class PhotoSceneBuilder : EntitySystem
{
    [Dependency] private PhotoLightingSystem _lighting = default!;
    [Dependency] private PhotoEquipmentSystem _equipment = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private PhotoVisibilitySystem _visibility = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PhotoAppearanceSystem _appearance = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedDecalSystem _decals = default!;
    [Dependency] private SharedRoofSystem _roofs = default!;

    private readonly record struct GridSpace(int Index, Vector2i Start);

    private bool TryGetBuckleHost(EntityUid uid, TransformComponent transform, out EntityUid host)
    {
        host = default;
        if (!TryComp<BuckleComponent>(uid, out var buckle) || !buckle.Buckled ||
            buckle.BuckledTo is not { } target || transform.ParentUid != target ||
            _containers.IsEntityInContainer(uid) || _containers.IsEntityInContainer(target))
            return false;

        host = Transform(target).ParentUid;
        return true;
    }

    internal bool CanFrame(EntityUid uid)
    {
        var transform = Transform(uid);
        if (transform.MapUid is not { } map || !_visibility.CanSee(uid))
            return false;

        var target = transform.GridUid ?? map;
        if (transform.ParentUid == target)
            return true;

        return TryGetBuckleHost(uid, transform, out var host) && host == target;
    }

    private sealed record AiView(EntityUid Eye, EntityUid Grid, HashSet<Vector2i> Tiles, Vector2 FlashPosition);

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
            ai == null && !CanFrame(viewer))
            return false;

        var lighting = Comp<MapComponent>(map).LightingEnabled;
        // Изменение CVar после запуска не создаёт дерево. Проверяем его до создания вспышки.
        if (!_lighting.Prepare(map, lighting))
            return false;

        var origin = _transform.GetMapCoordinates(viewer);
        if (!flash || !lighting)
            return TryBuildScene(map, origin, center, angle, ai, out result);

        // Источник без спрайта участвует и в отборе видимых объектов, и в сохранении света.
        // Удаляем его в том же тике, в том числе при отказе по лимитам кадра.
        var source = Spawn(null, new MapCoordinates(ai?.FlashPosition ?? center, origin.MapId));
        try
        {
            _lighting.EnableFlash(source, ai != null);
            return TryBuildScene(map, origin, center, angle, ai, out result);
        }
        finally
        {
            // Сначала исключаем свет из дерева, пока у источника ещё есть Transform.
            _lighting.RemoveFlash(source);
        }
    }

    private bool TryBuildScene(EntityUid map, MapCoordinates origin, Vector2 center, Angle angle, AiView? ai,
        [NotNullWhen(true)] out PhotoSnapshot? result)
    {
        result = null;
        var maxCandidates = _cfg.GetCVar(SunriseCCVars.PhotoCandidates);
        var maxLayers = Math.Min(PhotoSnapshot.MaxLayers, _cfg.GetCVar(SunriseCCVars.PhotoLayers));
        var scene = new SceneContext(map, origin, new PhotoCamera(center, angle), maxLayers) { Ai = ai };
        var candidates = _lookup.GetEntitiesIntersecting(origin.MapId, scene.Bounds, LookupFlags.Uncontained);
        if (candidates.Count > maxCandidates ||
            !TryCollectTiles(scene, maxCandidates) ||
            ai != null && !scene.Spaces.ContainsKey(ai.Grid) ||
            !TryCollectEntities(scene, candidates) ||
            !TryCollectDecals(scene))
            return false;

        var lighting = Comp<MapComponent>(map).LightingEnabled;
        var available = maxLayers - scene.Tiles.Count - scene.Decals.Count;
        if (!_equipment.TryCollect(scene.Layers, available) ||
            !_lighting.TryCollect(origin, scene.Camera, lighting, scene.Layers, available))
            return false;

        result = CreateSnapshot(scene, lighting);
        return true;
    }

    private sealed class SceneContext(EntityUid map, MapCoordinates origin, PhotoCamera camera, int maxLayers)
    {
        public AiView? Ai { get; init; }
        public readonly EntityUid Map = map;
        public readonly MapCoordinates Origin = origin;
        public readonly PhotoCamera Camera = camera;
        public readonly Box2Rotated Bounds = camera.Bounds(PhotoSnapshot.CaptureSide);
        public readonly int MaxLayers = maxLayers;
        public readonly float FrameRange = Vector2.Distance(origin.Position, camera.Center) + PhotoSnapshot.Side / MathF.Sqrt(2);
        public readonly float CaptureRange = Vector2.Distance(origin.Position, camera.Center) + PhotoSnapshot.CaptureSide / MathF.Sqrt(2) + 1;
        public bool HasLight;
        public readonly List<PhotoTile> Tiles = new();
        public readonly List<PhotoDecal> Decals = new();
        public readonly List<SceneLayer> Layers = new();
        public readonly List<PhotoGrid> Grids = new();
        public readonly Dictionary<EntityUid, GridSpace> Spaces = new();
        public readonly HashSet<(EntityUid Grid, Vector2i Cell)> VisibleTiles = new();
        public readonly HashSet<(EntityUid Grid, Vector2i Cell)> DimFloors = new();
        public readonly HashSet<(EntityUid Grid, Vector2i Cell)> LitTiles = new();
        public readonly HashSet<(EntityUid Grid, Vector2i Cell)> SurfaceTiles = new();
    }

    private PhotoSnapshot CreateSnapshot(SceneContext scene, bool lighting)
    {
        var ambient = CompOrNull<MapLightComponent>(scene.Map)?.AmbientLightColor ?? MapLightComponent.DefaultColor;
        var entities = new PhotoEntity[scene.Layers.Count];
        for (var i = 0; i < scene.Layers.Count; i++)
        {
            var (layer, uid, _) = scene.Layers[i];
            entities[i] = new PhotoEntity(layer, _appearance.CaptureState(uid, layer.Prototype, _timing.CurTick));
        }

        return new PhotoSnapshot(scene.Tiles.ToArray(), entities, scene.Decals.ToArray(), scene.Grids.ToArray(), lighting, ambient,
            CompOrNull<ParallaxComponent>(scene.Map)?.Parallax, scene.Camera.Local(scene.Origin.Position),
            scene.Ai is { } ai ? CaptureMask(ai, scene.Spaces[ai.Grid].Start) : null);
    }

    private static Vector2i[] CaptureMask(AiView ai, Vector2i start)
    {
        // Камеры могут видеть далеко за пределами кадра. Передаём только его окрестность с запасом на поворот.
        var mask = new List<Vector2i>();
        const int radius = PhotoSnapshot.Side;
        for (var y = -radius; y < PhotoSnapshot.Side + radius; y++)
        for (var x = -radius; x < PhotoSnapshot.Side + radius; x++)
        {
            var cell = new Vector2i(x, y);
            if (ai.Tiles.Contains(start + cell))
                mask.Add(cell);
        }

        return mask.ToArray();
    }

    private bool TryCollectEntities(SceneContext scene, IEnumerable<EntityUid> candidates)
    {
        var mounts = new List<((EntityUid Grid, Vector2i Cell) Tile, PhotoLayer Layer, EntityUid Uid)>();
        foreach (var uid in candidates)
        {
            var transform = Transform(uid);
            var parent = transform.ParentUid;
            var buckled = false;
            var onGrid = scene.Spaces.TryGetValue(parent, out var space);
            if (!onGrid && parent != scene.Map && TryGetBuckleHost(uid, transform, out var host))
            {
                onGrid = scene.Spaces.TryGetValue(host, out space);
                if (onGrid || host == scene.Map)
                {
                    parent = host;
                    buckled = true;
                }
            }

            if ((!onGrid && parent != scene.Map) || !_visibility.IsPublic(uid) || HasComp<MapGridComponent>(uid))
                continue;

            var point = _transform.GetMapCoordinates(uid);
            var relative = scene.Camera.Local(point.Position);
            if (MathF.Max(MathF.Abs(relative.X), MathF.Abs(relative.Y)) >= PhotoSnapshot.CaptureSide / 2f ||
                _visibility.VisiblePrototype(uid) is not { } prototype || !_appearance.HasSprite(prototype))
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
            if (scene.Ai is { } ai)
            {
                if (uid == ai.Eye || !onGrid || !ai.Tiles.Contains(cell) ||
                    !structure && !_visibility.IsLit(point))
                    continue;
            }
            else if (surface && onGrid)
            {
                var gridRotation = _transform.GetWorldRotation(parent);
                if (!_visibility.GeometryVisible(scene.Origin, point, gridRotation, scene.CaptureRange, uid, out var lit))
                    continue;

                // Мобильная преграда в темноте передаётся только как тень через CaptureLighting.
                if (!lit && (!structure || !transform.Anchored))
                    continue;

                if (lit)
                {
                    scene.HasLight |= scene.Camera.IntersectsSurface(point.Position, gridRotation);
                    scene.SurfaceTiles.Add((parent, cell));
                    scene.LitTiles.Add((parent, cell));
                }

                if (scene.VisibleTiles.Add((parent, cell)))
                    AddTile((parent, Comp<MapGridComponent>(parent)), cell, space, scene.Tiles);
            }
            else if (onGrid && transform.Anchored && TryComp<WallMountComponent>(uid, out var mounted) &&
                     !_visibility.InSight(scene.Origin, point, range: scene.CaptureRange))
            {
                // Проверяем направление так же, как WallMountVisibilityOverlay.
                // Освещённая опора может встретиться позже самого устройства.
                var facing = _transform.GetWorldRotation(uid) + mounted.Direction;
                var toward = Angle.FromWorldVec(scene.Origin.Position - point.Position);
                if (mounted.DirectionalVisibility && mounted.Arc < Math.Tau &&
                    Math.Abs(Angle.ShortestDistance(toward, facing)) >= mounted.Arc / 2)
                    continue;

                mount = true;
            }
            else
            {
                if (!_visibility.Visible(scene.Origin, point, surface ? uid : null, scene.CaptureRange) ||
                    onGrid && !scene.VisibleTiles.Contains((parent, cell)))
                    continue;

                if (surface)
                    scene.HasLight |= scene.Camera.Contains(point.Position);
            }

            var local = onGrid ? gridLocal - (Vector2) space.Start : relative + new Vector2(PhotoSnapshot.HalfSide);
            var rotation = onGrid
                ? (buckled ? _transform.GetWorldRotation(uid) - _transform.GetWorldRotation(parent) : transform.LocalRotation)
                : _transform.GetWorldRotation(uid) - scene.Camera.Angle;
            var layer = new PhotoLayer(local,
                Prototype: prototype, Rotation: (float) rotation.Theta, Anchored: onGrid && !buckled && transform.Anchored,
                Grid: onGrid ? space.Index : -1);
            if (mount)
                mounts.Add(((parent, cell), layer, uid));
            else
                scene.Layers.Add(new SceneLayer(layer, uid, surface));
            if (scene.Tiles.Count + scene.Layers.Count > scene.MaxLayers)
                return false;
        }

        if (!scene.HasLight)
            return false;

        foreach (var (tile, layer, uid) in mounts)
        {
            if (scene.SurfaceTiles.Contains(tile))
                scene.Layers.Add(new SceneLayer(layer, uid, false));
        }

        if (scene.Tiles.Count + scene.Layers.Count > scene.MaxLayers)
            return false;

        return true;
    }
}
