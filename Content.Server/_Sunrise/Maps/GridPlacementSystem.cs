using System.Numerics;
using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared.Damage.Components;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Wall;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Maps;

public enum PlacementError : byte
{
    MissingFloor,
    Wall,
    Blocked,
    NoExit,
}

/// <summary>Проверка и подготовка квадратных площадок на гриде. Радиус задаётся в тайлах от центра.</summary>
public sealed partial class GridPlacementSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private ITileDefinitionManager _tileDefMan = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    /// <summary>
    /// Проверяет, является ли тайл пустым, решёткой или космическим (по определению тайла MapAtmosphere / isSpace).
    /// </summary>
    public bool IsEmptyOrSpaceTile(EntityUid gridUid, MapGridComponent grid, Vector2i indices)
    {
        var tileRef = _maps.GetTileRef(gridUid, grid, indices);
        if (tileRef.Tile.IsEmpty)
            return true;

        var tileDef = (ContentTileDefinition)_tileDefMan[tileRef.Tile.TypeId];
        return tileDef.MapAtmosphere;
    }

    public bool TryFindFloorArea(EntityUid gridUid, MapGridComponent grid, Vector2i preferred, int maxRadius,
        int radius, out Vector2i safeCenter, bool interior = false)
    {
        for (var r = 0; r <= maxRadius; r++)
        {
            for (var ox = -r; ox <= r; ox++)
            {
                for (var oy = -r; oy <= r; oy++)
                {
                    if (Math.Max(Math.Abs(ox), Math.Abs(oy)) != r)
                        continue;

                    var candidate = preferred + new Vector2i(ox, oy);
                    if (HasFloor(gridUid, grid, candidate, radius, interior))
                    {
                        safeCenter = candidate;
                        return true;
                    }
                }
            }
        }

        safeCenter = preferred;
        return false;
    }

    private bool HasFloor(EntityUid uid, MapGridComponent grid, Vector2i center, int radius, bool interior)
    {
        for (var x = -radius; x <= radius; x++)
        for (var y = -radius; y <= radius; y++)
        {
            var tile = center + new Vector2i(x, y);
            if (IsEmptyOrSpaceTile(uid, grid, tile) || interior && IsExposed(uid, grid, tile))
                return false;
        }
        return true;
    }

    private bool IsExposed(EntityUid uid, MapGridComponent grid, Vector2i tile)
    {
        return IsEmptyOrSpaceTile(uid, grid, tile + new Vector2i(1, 0)) ||
               IsEmptyOrSpaceTile(uid, grid, tile + new Vector2i(-1, 0)) ||
               IsEmptyOrSpaceTile(uid, grid, tile + new Vector2i(0, 1)) ||
               IsEmptyOrSpaceTile(uid, grid, tile + new Vector2i(0, -1));
    }

    public Vector2i PickAdjacentTile(EntityUid uid, MapGridComponent grid, Vector2i center, int distance)
    {
        ReadOnlySpan<Vector2i> offsets = [new(distance, 0), new(-distance, 0), new(0, distance), new(0, -distance)];
        foreach (var offset in offsets)
        {
            if (HasFloor(uid, grid, center + offset, 0, true))
                return center + offset;
        }
        return center + offsets[0];
    }

    /// <summary>Для отладочного размещения. Достраивает пол и удаляет препятствия внутри помещения.</summary>
    public void PrepareArea(EntityUid uid, MapGridComponent grid, Vector2i center, int radius, ProtoId<ContentTileDefinition> floor)
    {
        if (_tileDefMan.TryGetDefinition(floor, out var tileDef))
        {
            for (var x = -radius; x <= radius; x++)
            for (var y = -radius; y <= radius; y++)
            {
                var tile = center + new Vector2i(x, y);
                if (IsEmptyOrSpaceTile(uid, grid, tile))
                    _maps.SetTile(uid, grid, tile, new Tile(tileDef.TileId));
            }
        }

        for (var x = -radius; x <= radius; x++)
        for (var y = -radius; y <= radius; y++)
        {
            var tile = center + new Vector2i(x, y);
            if (!IsExposed(uid, grid, tile))
                ClearBlockingAnchoredOnTile(uid, grid, tile);
        }
    }

    private void ClearBlockingAnchoredOnTile(EntityUid gridUid, MapGridComponent grid, Vector2i indices)
    {
        var toDelete = new List<EntityUid>();
        var anchored = _maps.GetAnchoredEntities(gridUid, grid, indices);
        while (anchored.MoveNext(out var entNullable))
        {
            if (entNullable is not { } ent)
                continue;

            if (TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent) || HasComp<GodmodeComponent>(ent))
                continue;

            if (_physicsQuery.TryGetComponent(ent, out var phys) && phys.Hard && phys.CanCollide)
                toDelete.Add(ent);
        }

        // Сразу освобождаем тайл для повторной проверки в том же тике.
        foreach (var ent in toDelete)
            Del(ent);
    }

    public PlacementError? CheckArea<TIgnore>(EntityUid uid, MapGridComponent grid, Vector2i center,
        int radius, ReadOnlySpan<Vector2i> exits) where TIgnore : Component
    {
        for (var x = -radius; x <= radius; x++)
        for (var y = -radius; y <= radius; y++)
        {
            var tile = center + new Vector2i(x, y);
            if (IsEmptyOrSpaceTile(uid, grid, tile))
                return PlacementError.MissingFloor;

            var anchored = _maps.GetAnchoredEntities(uid, grid, tile);
            while (anchored.MoveNext(out var ent))
            {
                if (HasComp<TIgnore>(ent))
                    continue;
                if (HasComp<WallComponent>(ent))
                    return PlacementError.Wall;
                if (_physicsQuery.TryComp(ent, out var body) && body.Hard && body.CanCollide &&
                    SunriseDismantle.IsStructuralBarrier(body.CollisionLayer))
                    return PlacementError.Blocked;
            }
        }

        foreach (var offset in exits)
        {
            if (IsFreeTile(uid, grid, center + offset))
                return null;
        }
        return exits.IsEmpty ? null : PlacementError.NoExit;
    }

    public bool IsFreeTile(EntityUid uid, MapGridComponent grid, Vector2i tile)
    {
        if (IsEmptyOrSpaceTile(uid, grid, tile))
            return false;

        var anchored = _maps.GetAnchoredEntities(uid, grid, tile);
        while (anchored.MoveNext(out var ent))
        {
            if (_physicsQuery.TryComp(ent, out var body) && body.CanCollide && body.Hard &&
                (body.CollisionLayer & (int) CollisionGroup.MobMask) != 0)
                return false;
        }
        return true;
    }

    /// <summary>Перемещает только прямых потомков грида, сохраняя содержимое контейнеров.</summary>
    public void ClearArea(EntityCoordinates origin, float range, float halfExtent, ReadOnlySpan<Vector2i> exitOffsets,
        Predicate<EntityUid> exclude, Action<EntityUid, Vector2> onMoved)
    {
        if (_transform.GetGrid(origin) is not { } gridUid || TerminatingOrDeleted(gridUid) ||
            !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var gridOrigin = _transform.WithEntityId(origin, gridUid);
        var center = _maps.CoordinatesToTile(gridUid, grid, gridOrigin);
        var exits = new List<Vector2i>();
        foreach (var offset in exitOffsets)
        {
            if (offset != Vector2i.Zero && IsFreeTile(gridUid, grid, center + offset))
                exits.Add(offset);
        }
        if (exits.Count == 0)
            return;

        var rotation = _transform.GetWorldRotation(gridUid);
        var entities = new HashSet<EntityUid>();
        _lookup.GetEntitiesInRange(gridOrigin, range, entities, LookupFlags.All);

        var index = 0;
        foreach (var ent in entities)
        {
            if (TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent) || exclude(ent) ||
                !_xformQuery.TryComp(ent, out var xform) || xform.ParentUid != gridUid ||
                !_physicsQuery.TryComp(ent, out var body) ||
                xform.Anchored && (!body.Hard || !body.CanCollide))
                continue;

            var delta = xform.Coordinates.Position - gridOrigin.Position;
            if (MathF.Abs(delta.X) >= halfExtent || MathF.Abs(delta.Y) >= halfExtent)
                continue;

            if (xform.Anchored)
                _transform.Unanchor(ent, xform);

            var offset = exits[index++ % exits.Count];
            _transform.SetCoordinates(ent, _maps.GridTileToLocal(gridUid, grid, center + offset));
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: body);

            onMoved(ent, rotation.RotateVec(Vector2.Normalize(new Vector2(offset.X, offset.Y))));
        }
    }
}
