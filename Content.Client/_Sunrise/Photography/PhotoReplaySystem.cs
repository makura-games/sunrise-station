using System.Linq;
using Content.Client.Decals.Overlays;
using Content.Client.Light;
using Content.Client.Parallax;
using Robust.Shared.Enums;
using System.Numerics;
using Content.Shared._Sunrise.Photography;
using Content.Shared.Decals;
using Content.Shared.Parallax;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Timing;
using Robust.Client.UserInterface;
using Robust.Shared.ComponentTrees;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._Sunrise.Photography;

/// <summary>
/// Воспроизведение одного полного кадра. Глобальный ApplyGameState меняет таблицу
/// сетевых сущностей и сессии раунда, поэтому здесь применяем состояния к локальным сущностям.
/// </summary>
public sealed partial class PhotoReplaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SharedRoofSystem _roofs = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDecalSystem _decals = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IClientGameTiming _timing = default!;
    [Dependency] private SharedLightTreeSystem _lights = default!;
    [Dependency] private OccluderSystem _occluders = default!;

    // У Clyde общий список для всех видов. Рисуем только сохранённый мир, без слоёв
    // наблюдателя. Декали, фон и освещение движок тоже проводит через Overlay.
    internal void RenderFrame(Action render, Overlay? sceneOverlay = null, Overlay? lightSource = null)
    {
        const OverlaySpace screen = OverlaySpace.ScreenSpace | OverlaySpace.ScreenSpaceBelowWorld;
        var hidden = _overlays.AllOverlays.Where(overlay =>
            (overlay.Space & ~screen) != 0 &&
            overlay is not (DecalOverlay or ParallaxOverlay or RoofOverlay or TileEmissionOverlay
                or BeforeLightTargetOverlay or LightBlurOverlay or AfterLightTargetOverlay)).ToArray();
        try
        {
            foreach (var overlay in hidden)
                _overlays.RemoveOverlay(overlay);
            if (lightSource != null)
                _overlays.AddOverlay(lightSource);
            if (sceneOverlay != null)
                _overlays.AddOverlay(sceneOverlay);
            render();
        }
        finally
        {
            if (sceneOverlay != null)
                _overlays.RemoveOverlay(sceneOverlay);
            if (lightSource != null)
                _overlays.RemoveOverlay(lightSource);
            foreach (var overlay in hidden)
                _overlays.AddOverlay(overlay);
        }
    }

    internal EntityUid? Restore(PhotoSnapshot snapshot, out MapId mapId, out int layerCount)
    {
        layerCount = 0;
        mapId = default;
        if (snapshot.Frame == null || snapshot.Version != PhotoSnapshot.CurrentVersion ||
            snapshot.Frame.EntityStates.Value.Count > PhotoSnapshot.MaxLayers)
            return null;

        var map = _maps.CreateMap(out mapId);
        try
        {
            // Clyde рассчитывает FOV в проходе освещения. На картах без света сохраняем полную яркость.
            Comp<MapComponent>(map).LightingEnabled = true;
            _maps.SetAmbientLight(mapId, snapshot.LightingEnabled ? snapshot.AmbientLight : Color.White);
            if (snapshot.Parallax is { } parallax)
                EnsureComp<ParallaxComponent>(map).Parallax = parallax;

            var grids = new Entity<MapGridComponent>[snapshot.Grids.Length];
            var roofs = new RoofComponent?[grids.Length];
            for (var i = 0; i < grids.Length; i++)
            {
                var pose = snapshot.Grids[i];
                var grid = _maps.CreateGridEntity(map);
                // Кадр рисуется один раз. Интерполяция от нулевого угла смещает объекты при первом рендере.
                _transform.SetLocalPositionNoLerp(grid.Owner, pose.Origin);
                _transform.SetLocalRotationNoLerp(grid.Owner, new Angle(pose.Rotation));
                grids[i] = grid;
            }

            foreach (var tile in snapshot.Tiles)
            {
                if (!_tiles.TryGetDefinition(tile.Id, out var definition))
                    continue;

                var grid = grids[tile.Grid];
                ref var roof = ref roofs[tile.Grid];
                var cell = new Vector2i((int) tile.Position.X, 2 - (int) tile.Position.Y);
                _maps.SetTile(grid.Owner, grid.Comp, cell,
                    new Tile(definition.TileId, variant: tile.Variant, rotationMirroring: tile.RotationMirroring));
                if (snapshot.LightingEnabled && tile.Roof is { } color)
                {
                    if (roof == null)
                    {
                        roof = EnsureComp<RoofComponent>(grid.Owner);
                        roof.Color = color;
                    }

                    if (color == roof.Color)
                        _roofs.SetRoof((grid.Owner, grid.Comp, roof), cell, true);
                    else
                    {
                        var marker = Spawn(null, new EntityCoordinates(grid.Owner, (Vector2) cell + new Vector2(0.5f)));
                        EnsureComp<IsRoofComponent>(marker).Color = color;
                    }
                }
                layerCount++;
            }

            foreach (var (index, decal) in snapshot.Decals)
            {
                if (_decals.TryAddDecal(decal, new EntityCoordinates(grids[index].Owner, decal.Coordinates + new Vector2(0.5f)), out _))
                    layerCount++;
            }

            var entities = new List<(EntityUid Uid, PhotoLayer Pose, EntityState State)>();
            foreach (var (pose, state) in snapshot.ReplayLayers())
            {
                var position = new Vector2(pose.Position.X + 0.5f, 2.5f - pose.Position.Y);
                var parent = pose.Grid < 0 ? map : grids[pose.Grid].Owner;
                var uid = EntityManager.CreateEntityUninitialized(pose.Prototype,
                    new EntityCoordinates(parent, position), rotation: new Angle(pose.Rotation));
                // Локальные копии персонажей не подключены к сессиям и иначе получают значок SSD.
                RemComp<Content.Shared.SSDIndicator.SSDIndicatorComponent>(uid);
                entities.Add((uid, pose, state));
            }

            // Как при загрузке контрольной точки, сначала создаём все сущности, затем
            // применяем полные состояния до запуска компонентов. MapInit раунда не вызываем.
            using StateApplicationGuard? guard = _timing.ApplyingState ? null : _timing.StartStateApplicationArea();
            foreach (var (uid, _, state) in entities)
                ApplyState(uid, state);

            foreach (var (uid, pose, _) in entities)
            {
                EntityManager.InitializeAndStartEntity(uid, doMapInit: false);
                if (pose.Anchored && !Transform(uid).Anchored)
                    _transform.AnchorEntity((uid, Transform(uid)), grids[pose.Grid], new Vector2i(
                        (int) MathF.Floor(pose.Position.X + 0.5f), (int) MathF.Floor(2.5f - pose.Position.Y)));
                layerCount++;
            }

            // Вставка вызывает штатные события тела, инвентаря и рук. Внешность,
            // экипировку и маркировки строят те же клиентские системы, что в раунде.
            foreach (var (uid, pose, _) in entities)
            {
                if (pose.Container == null)
                    continue;

                try
                {
                    if ((uint) pose.ParentIndex < (uint) entities.Count &&
                        _containers.TryGetContainer(entities[pose.ParentIndex].Uid, pose.Container, out var container) &&
                        _containers.Insert(uid, container, force: true))
                        continue;

                    Log.Warning($"Missing or incompatible photo container {pose.Container}");
                }
                catch (Exception e)
                {
                    Log.Warning($"Failed to restore photo container {pose.Container}: {e}");
                }

                QueueDel(uid);
                layerCount--;
            }

            _lights.UpdateTreePositions();
            _occluders.UpdateTreePositions();
            return map;
        }
        catch (Exception e)
        {
            QueueDel(map);
            Log.Error($"Photo playback failed: {e}");
            return null;
        }
    }

    private void ApplyState(EntityUid uid, EntityState state)
    {
        foreach (var change in state.ComponentChanges.Value)
        {
            // Прототип уже применён при создании. Метаданные кадра не содержат локального NetEntity.
            if (change.State is MetaDataComponentState or null)
                continue;

            var registration = _factory.GetRegistration(change.NetID);
            if (!TryComp(uid, registration.Type, out var component))
            {
                component = _factory.GetComponent(registration);
                AddComp(uid, component);
            }

            var handle = new ComponentHandleState(change.State, null);
            EntityManager.EventBus.RaiseComponentEvent(uid, component, ref handle);
        }
    }
}

internal sealed class PhotoReplayControl(PhotoSnapshot scene) : Control
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private EntityUid? _map;
    private MapId _mapId;
    internal MapId SceneMap => _mapId;
    private IRenderTexture? _frame;
    internal int LayerCount { get; private set; }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        RemoveAllChildren();
        _map = _entities.System<PhotoReplaySystem>().Restore(scene, out _mapId, out var count);
        LayerCount = count;
        if (_map == null)
            AddChild(new Robust.Client.UserInterface.Controls.Label { Text = Loc.GetString("photo-snapshot-unavailable") });
    }

    private const int FrameSize = PhotoSnapshot.Side * 32;
    private readonly List<UIBox2>? _blindSpots = BuildBlindSpots(scene);

    // Маска остаётся привязана к гриду в момент съёмки. Растеризуем один раз,
    // чтобы при произвольном повороте и смещении глаза не проступали края спрайтов.
    internal static List<UIBox2>? BuildBlindSpots(PhotoSnapshot snapshot)
    {
        if (snapshot.AiTiles == null)
            return null;

        var cells = snapshot.AiTiles.ToHashSet();
        var grid = snapshot.Grids.Single();
        var rotation = new Angle(-grid.Rotation);
        var spans = new List<UIBox2>();
        for (var y = 0; y < FrameSize; y++)
        {
            var start = -1;
            for (var x = 0; x <= FrameSize; x++)
            {
                var point = new Vector2(x + 0.5f, FrameSize - y - 0.5f) / 32f;
                var local = rotation.RotateVec(point - grid.Origin);
                if (x < FrameSize && !cells.Contains(new Vector2i((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y))))
                {
                    if (start < 0)
                        start = x;
                    continue;
                }

                if (start < 0)
                    continue;

                var left = start / (float) FrameSize;
                var right = x / (float) FrameSize;
                var top = y / (float) FrameSize;
                var bottom = (y + 1f) / FrameSize;
                if (spans.Count > 0 && spans[^1] is var last && last.Left == left && last.Right == right && last.Bottom == top)
                    spans[^1] = new UIBox2(left, last.Top, right, bottom);
                else
                    spans.Add(new UIBox2(left, top, right, bottom));
                start = -1;
            }
        }

        return spans;
    }

    internal static Robust.Shared.Graphics.Eye CreateEye(PhotoSnapshot snapshot, MapId mapId)
    {
        return new Robust.Shared.Graphics.Eye
        {
            Position = new MapCoordinates(new Vector2(PhotoSnapshot.Side / 2f) + snapshot.ViewerOffset, mapId),
            Offset = -snapshot.ViewerOffset,
            Zoom = Vector2.One,
            DrawFov = snapshot.AiTiles == null,
            DrawLight = true,
        };
    }

    protected override void Draw(IRenderHandle handle)
    {
        if (_frame == null)
        {
            if (_map == null)
            {
                base.Draw(handle);
                return;
            }

            // В область расчёта теней включаем наблюдателя, на фото выводим только центральные 3×3.
            var offset = Vector2.Min(Vector2.Abs(scene.ViewerOffset), new Vector2(PhotoAim.MaxDistance)) * 32;
            var padding = new Vector2i((int) MathF.Ceiling(offset.X), (int) MathF.Ceiling(offset.Y));
            var size = new Vector2i(FrameSize, FrameSize) + padding * 2;
            using var viewport = IoCManager.Resolve<IClyde>().CreateViewport(size, "PhotoReplay");
            viewport.AutomaticRender = false;
            viewport.ClearColor = Color.Black;
            viewport.Eye = CreateEye(scene, _mapId);
            try
            {
                _entities.System<PhotoReplaySystem>().RenderFrame(viewport.Render);
                _frame = IoCManager.Resolve<IClyde>().CreateRenderTarget(new Vector2i(FrameSize, FrameSize),
                    new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb, false), name: "PhotoFrame");
                handle.RenderInRenderTarget(_frame, () =>
                {
                    handle.SetScissor(null);
                    var screen = handle.DrawingHandleScreen;
                    screen.SetTransform(Matrix3x2.Identity);
                    screen.DrawTextureRectRegion(viewport.RenderTarget.Texture,
                        UIBox2.FromDimensions(Vector2.Zero, new Vector2(FrameSize)),
                        UIBox2.FromDimensions((Vector2) padding, new Vector2(FrameSize)));
                }, Color.Black);
            }
            finally
            {
                ReleaseScene();
            }
        }

        var extent = new Vector2(Math.Min(PixelSize.X, PixelSize.Y));
        var origin = Vector2.Round(((Vector2) PixelSize - extent) / 2);
        handle.DrawingHandleScreen.DrawTextureRect(_frame.Texture, UIBox2.FromDimensions(origin, extent));
        if (_blindSpots != null)
        {
            foreach (var span in _blindSpots)
            {
                var rect = new UIBox2(origin + span.TopLeft * extent, origin + span.BottomRight * extent);
                handle.DrawingHandleScreen.DrawRect(rect, Color.Black);
            }
        }
    }

    private void ReleaseScene()
    {
        if (_map is { } map && _entities.EntityExists(map))
            _entities.QueueDeleteEntity(map);
        _map = null;
    }

    protected override void ExitedTree()
    {
        ReleaseScene();
        _frame?.Dispose();
        _frame = null;
        base.ExitedTree();
    }
}
