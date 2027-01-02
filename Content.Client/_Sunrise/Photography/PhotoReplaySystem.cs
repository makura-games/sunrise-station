using System.Numerics;
using Content.Shared._Sunrise.Photography;
using Content.Shared.Decals;
using Content.Shared.Parallax;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Client.GameObjects;
using Robust.Client.Timing;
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

    internal EntityUid? Restore(PhotoSnapshot snapshot, out MapId mapId)
    {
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
                var cell = tile.Cell;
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
            }

            foreach (var (index, decal) in snapshot.Decals)
            {
                _decals.TryAddDecal(decal, new EntityCoordinates(grids[index].Owner, decal.Coordinates + new Vector2(0.5f)), out _);
            }

            var entities = new List<(EntityUid Uid, PhotoLayer Pose, ComponentChange[] State)>();
            foreach (var (pose, state) in snapshot.Entities)
            {
                var parent = pose.Grid < 0 ? map : grids[pose.Grid].Owner;
                var uid = EntityManager.CreateEntityUninitialized(pose.Prototype,
                    new EntityCoordinates(parent, pose.Position), rotation: new Angle(pose.Rotation));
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
                        (int) MathF.Floor(pose.Position.X), (int) MathF.Floor(pose.Position.Y)));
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

    private void ApplyState(EntityUid uid, ComponentChange[] state)
    {
        foreach (var change in state)
        {
            if (change.State == null)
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
