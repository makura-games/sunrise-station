using System.Numerics;
using Content.Server._Sunrise.Doors.Components;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Tag;
using Content.Shared.Whitelist;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.WorldConversion;

public sealed partial class WorldConversionSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ITileDefinitionManager _tileDef = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;
    [Dependency] private EntityQuery<SunriseMultiTileAirtightComponent> _multiTileQuery = default!;
    [Dependency] private EntityQuery<FixturesComponent> _fixturesQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private readonly List<EntityCoordinates> _multiTileBuffer = new();

    private static readonly HashSet<string> AlreadyConvertedPrototypes =
    [
        "WallBrass",
        "WallClock",
        "WallClockReinforced",
        "WallClockFalse",
        "WindowClockwork",
        "RegalWindow",
        "ReinforcedRegalWindow",
        "SunriseWallGear",
        "TableBrass",
        "ChairBrass",
        "PinionAirlock",
        "PinionAirlockGlass"
    ];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WorldConversionOnUseComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<WorldConversionRequestedEvent>(OnWorldConversionRequested);
    }

    private void OnWorldConversionRequested(WorldConversionRequestedEvent ev)
    {
        ConvertArea(ev.Center, ev.Radius, ev.MapId);
    }

    private void OnUseInHand(Entity<WorldConversionOnUseComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        ConvertArea(Transform(args.User).Coordinates, ent.Comp.Radius, ent.Comp.ConversionMap);
        args.Handled = true;
    }

    /// <summary>
    /// Converts tiles and entities in the specified area according to a conversion map.
    /// Optionally heals whitelisted entities in range.
    /// </summary>
    public void ConvertArea(
        EntityCoordinates center,
        float radius,
        ProtoId<WorldConversionMapPrototype> mapId,
        EntityWhitelist? healTargets = null,
        DamageSpecifier? healAmount = null)
    {
        if (!_proto.TryIndex(mapId, out var mapProto))
            return;

        var mapCoords = _transform.ToMapCoordinates(center);

        // 1. Grid tile conversion
        if (_transform.GetGrid(center) is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            var centerTile = _maps.CoordinatesToTile(gridUid, grid, center);
            var intRadius = (int)Math.Ceiling(radius);

            for (var x = -intRadius; x <= intRadius; x++)
            {
                for (var y = -intRadius; y <= intRadius; y++)
                {
                    if (x * x + y * y > radius * radius)
                        continue;

                    var indices = centerTile + new Vector2i(x, y);
                    var tileRef = _maps.GetTileRef(gridUid, grid, indices);

                    if (tileRef.Tile.IsEmpty)
                        continue;

                    var currentDef = (ContentTileDefinition)_tileDef[tileRef.Tile.TypeId];
                    if (mapProto.TileConversions.TryGetValue(currentDef.ID, out var targetTileId))
                    {
                        if (mapProto.FloorConversionChance < 1f && !_random.Prob(mapProto.FloorConversionChance))
                            continue;

                        var targetDef = (ContentTileDefinition)_tileDef[targetTileId];
                        _maps.SetTile(gridUid, grid, indices, new Tile(targetDef.TileId));
                    }
                    else if (mapProto.DefaultFloorTile != null && currentDef.ID != mapProto.DefaultFloorTile.Value)
                    {
                        if (mapProto.FloorConversionChance < 1f && !_random.Prob(mapProto.FloorConversionChance))
                            continue;

                        var defaultDef = (ContentTileDefinition)_tileDef[mapProto.DefaultFloorTile.Value];
                        _maps.SetTile(gridUid, grid, indices, new Tile(defaultDef.TileId));
                    }
                }
            }
        }

        // 2. Entity conversion and healing
        var entities = _lookup.GetEntitiesInRange(mapCoords, radius);
        foreach (var ent in entities)
        {
            // Heal allies if whitelist matches
            if (healTargets != null && healAmount != null && _whitelist.IsValid(healTargets, ent))
            {
                _damageable.TryChangeDamage(ent, healAmount);
            }

            var meta = MetaData(ent);
            if (meta.EntityPrototype == null)
                continue;

            var protoId = meta.EntityPrototype.ID;
            if (IsAlreadyConverted(protoId, mapProto))
                continue;

            var targetEntityProto = ResolveTargetPrototype(ent, protoId, mapProto, out var isWall);
            if (targetEntityProto != null && targetEntityProto.Value.Id != protoId)
            {
                var chance = isWall ? mapProto.WallConversionChance : 1f;
                if (mapProto.EntityConversionChances.TryGetValue(protoId, out var customChance))
                    chance = customChance;

                if (chance < 1f && !_random.Prob(chance))
                    continue;

                var xform = Transform(ent);
                var coords = xform.Coordinates;
                var rot = xform.LocalRotation;

                // Тройные шлюзы (3x1) заменяются тремя отдельными 1x1 латунными шлюзами по занимаемым тайлам.
                if (_doorQuery.HasComponent(ent) && TryConvertMultiTileAirlock(ent, xform, targetEntityProto.Value))
                    continue;

                QueueDel(ent);
                var newEnt = Spawn(targetEntityProto.Value, coords);
                _transform.SetLocalRotation(newEnt, rot);
            }
        }
    }

    private bool TryConvertMultiTileAirlock(EntityUid ent, TransformComponent xform, EntProtoId targetProto)
    {
        if (xform.GridUid is not { } gridUid || !_gridQuery.TryGetComponent(gridUid, out var grid))
            return false;

        _multiTileBuffer.Clear();
        var centerTile = _maps.CoordinatesToTile(gridUid, grid, xform.Coordinates);
        var rot = xform.LocalRotation;

        if (_multiTileQuery.TryGetComponent(ent, out var multiTile) && multiTile.ExtraTiles.Count > 0)
        {
            _multiTileBuffer.Add(_maps.GridTileToLocal(gridUid, grid, centerTile));
            foreach (var offset in multiTile.ExtraTiles)
            {
                var rotated = rot.RotateVec(offset);
                var tileOffset = new Vector2i((int)MathF.Round(rotated.X), (int)MathF.Round(rotated.Y));
                _multiTileBuffer.Add(_maps.GridTileToLocal(gridUid, grid, centerTile + tileOffset));
            }
        }
        else if (_fixturesQuery.TryGetComponent(ent, out var fixtures))
        {
            var hasBounds = false;
            var combinedBounds = Box2.UnitCentered;
            foreach (var fixture in fixtures.Fixtures.Values)
            {
                var bounds = fixture.Shape.ComputeAABB(new Transform(Vector2.Zero, Angle.Zero), 0);
                if (!hasBounds)
                {
                    combinedBounds = bounds;
                    hasBounds = true;
                }
                else
                {
                    combinedBounds = combinedBounds.Union(bounds);
                }
            }

            if (!hasBounds)
                return false;

            var alongX = combinedBounds.Width >= combinedBounds.Height;
            var extent = alongX ? combinedBounds.Width : combinedBounds.Height;
            if (extent <= 1.5f)
                return false;

            var tileCount = Math.Clamp((int)MathF.Round(extent), 2, 3);
            var localAxis = alongX ? new Vector2(1f, 0f) : new Vector2(0f, 1f);
            var axisCenter = alongX
                ? (combinedBounds.Left + combinedBounds.Right) * 0.5f
                : (combinedBounds.Bottom + combinedBounds.Top) * 0.5f;
            var startOffset = axisCenter - (tileCount - 1) * 0.5f;
            var centerGridPos = xform.ParentUid == gridUid
                ? xform.LocalPosition
                : _maps.GridTileToLocal(gridUid, grid, centerTile).Position;

            for (var i = 0; i < tileCount; i++)
            {
                var localOffset = localAxis * (startOffset + i);
                var rotatedOffset = rot.RotateVec(localOffset);
                var tile = _maps.CoordinatesToTile(gridUid, grid, new EntityCoordinates(gridUid, centerGridPos + rotatedOffset));
                var tileCoords = _maps.GridTileToLocal(gridUid, grid, tile);
                if (!_multiTileBuffer.Contains(tileCoords))
                    _multiTileBuffer.Add(tileCoords);
            }
        }
        else
        {
            return false;
        }

        QueueDel(ent);
        foreach (var tileCoords in _multiTileBuffer)
        {
            var spawned = Spawn(targetProto, tileCoords);
            _transform.SetLocalRotation(spawned, rot);
            if (_xformQuery.TryGetComponent(spawned, out var spawnedXform) && !spawnedXform.Anchored)
                _transform.AnchorEntity((spawned, spawnedXform));
        }

        return true;
    }

    private bool IsAlreadyConverted(string protoId, WorldConversionMapPrototype mapProto)
    {
        if (AlreadyConvertedPrototypes.Contains(protoId))
            return true;

        if (mapProto.EntityConversions.ContainsValue(protoId) ||
            mapProto.WallConversions.ContainsValue(protoId) ||
            mapProto.TagConversions.ContainsValue(protoId))
        {
            return true;
        }

        foreach (var parent in _proto.EnumerateParents<EntityPrototype>(protoId))
        {
            if (AlreadyConvertedPrototypes.Contains(parent.ID))
                return true;
        }

        return false;
    }

    private EntProtoId? ResolveTargetPrototype(EntityUid ent, string protoId, WorldConversionMapPrototype mapProto, out bool isWall)
    {
        if (mapProto.EntityConversions.TryGetValue(protoId, out var directTarget))
        {
            isWall = false;
            return directTarget;
        }

        if (mapProto.WallConversions.TryGetValue(protoId, out var wallTarget))
        {
            isWall = true;
            return wallTarget;
        }

        EntProtoId? fallbackParentTarget = null;
        var fallbackIsWall = false;
        foreach (var parent in _proto.EnumerateParents<EntityPrototype>(protoId))
        {
            // Prefer glass airlocks over base Airlock during multiple inheritance
            if (parent.ID == "AirlockGlass" && mapProto.EntityConversions.TryGetValue("AirlockGlass", out var glassTarget))
            {
                isWall = false;
                return glassTarget;
            }

            if (fallbackParentTarget != null)
                continue;

            if (mapProto.EntityConversions.TryGetValue(parent.ID, out var parentEntityTarget))
            {
                fallbackParentTarget = parentEntityTarget;
                fallbackIsWall = false;
            }
            else if (mapProto.WallConversions.TryGetValue(parent.ID, out var parentWallTarget))
            {
                fallbackParentTarget = parentWallTarget;
                fallbackIsWall = true;
            }
        }

        if (fallbackParentTarget != null)
        {
            isWall = fallbackIsWall;
            return fallbackParentTarget;
        }

        foreach (var (tag, tagTarget) in mapProto.TagConversions)
        {
            if (_tag.HasTag(ent, tag))
            {
                isWall = false;
                return tagTarget;
            }
        }

        isWall = false;
        return null;
    }
}
