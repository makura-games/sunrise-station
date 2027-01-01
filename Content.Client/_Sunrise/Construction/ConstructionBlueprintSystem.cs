using System.Numerics;
using Content.Client.Construction;
using Content.Shared._Sunrise.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Input;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Rotatable;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Construction;

/// <summary>
/// Клиентская система предпросмотра, перемещения и размещения призраков строительства по чертежу.
/// </summary>
public sealed partial class ConstructionBlueprintSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    private EntityUid? _activeBlueprint;
    private readonly List<ActiveBlueprintGhost> _activeGhosts = new();
    private readonly HashSet<EntityUid> _activeGhostUids = new();
    private int _rotationSteps;
    private bool _isMoving;

    private readonly record struct ActiveBlueprintGhost(
        EntityUid GhostUid,
        ConstructionPrototype Prototype,
        EntityCoordinates OriginalCoords,
        Direction OriginalDir,
        Vector2 AnchorOffset,
        bool IsDeployed);

    public override void Initialize()
    {
        base.Initialize();

        CommandBinds.Builder
            .Bind(EngineKeyFunctions.Use, new PointerInputCmdHandler(OnConfirmPlacement))
            .Bind(EngineKeyFunctions.UseSecondary, new PointerInputCmdHandler(OnRotateOrCancelSecondary))
            .BindBefore(
                ContentKeyFunctions.RotateObjectClockwise,
                new PointerInputCmdHandler(OnRotateClockwise, outsidePrediction: true),
                typeof(RotatableSystem))
            .BindBefore(
                ContentKeyFunctions.RotateObjectCounterclockwise,
                new PointerInputCmdHandler(OnRotateCounterclockwise, outsidePrediction: true),
                typeof(RotatableSystem))
            .Register<ConstructionBlueprintSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<ConstructionBlueprintSystem>();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_isMoving || _activeBlueprint == null)
            return;

        if (!TryComp<ConstructionBlueprintComponent>(_activeBlueprint, out var bpComp) ||
            _player.LocalEntity is not { } user)
        {
            CancelMovement(restoreOriginal: false);
            return;
        }

        CleanupDeletedGhosts();
        if (_activeGhosts.Count == 0)
        {
            _isMoving = false;
            _activeBlueprint = null;
            return;
        }

        _activeGhostUids.Clear();
        foreach (var active in _activeGhosts)
        {
            _activeGhostUids.Add(active.GhostUid);
        }

        var screenPos = _input.MouseScreenPosition;
        if (!screenPos.IsValid)
            return;

        var mapCoords = _eye.PixelToMap(screenPos);
        var hasGrid = _map.TryFindGridAt(mapCoords, out var gridUid, out var grid);
        var localAnchor = hasGrid
            ? SnapToTileGrid(_transform.ToCoordinates(gridUid, mapCoords).Position, grid!)
            : Vector2.Zero;
        var rotAngle = Angle.FromDegrees(90 * _rotationSteps);

        foreach (var item in _activeGhosts)
        {
            var rotatedOffset = rotAngle.RotateVec(item.AnchorOffset);
            var targetDir = RotateDirection(item.OriginalDir, _rotationSteps);
            var targetCoords = hasGrid
                ? new EntityCoordinates(gridUid, localAnchor + rotatedOffset)
                : _transform.ToCoordinates(mapCoords.Offset(rotatedOffset));

            _transform.SetCoordinates(item.GhostUid, targetCoords);
            _transform.SetLocalRotation(item.GhostUid, targetDir.ToAngle());

            var canBuild = hasGrid && CanPlaceGhost(bpComp, item.Prototype, targetCoords, targetDir, user, gridUid, grid!);

            if (_spriteQuery.TryComp(item.GhostUid, out var sprite))
                _sprite.SetColor((item.GhostUid, sprite), canBuild ? bpComp.ValidGhostColor : bpComp.InvalidGhostColor);
        }
    }
    [SubscribeLocalEvent]
    private void OnUseInHand(Entity<ConstructionBlueprintComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !_timing.IsFirstTimePredicted)
            return;

        if (_player.LocalEntity is not { } user || args.User != user)
            return;

        args.Handled = true;

        if (ent.Comp.Entries.Count == 0)
        {
            TryScanAndSave(ent, user);
            return;
        }

        CleanupDeletedGhosts();

        if (_activeBlueprint == ent.Owner && _activeGhosts.Count > 0)
        {
            if (_isMoving)
            {
                CancelMovement(restoreOriginal: true);
            }
            else
            {
                _isMoving = true;
                _rotationSteps = 0;
                RestoreMissingPreviews(ent, user);
                _popup.PopupEntity(Loc.GetString("construction-blueprint-moving"), user, user);
            }

            return;
        }

        foreach (var item in _activeGhosts)
        {
            if (!item.IsDeployed && Exists(item.GhostUid))
                Del(item.GhostUid);
        }

        _activeGhosts.Clear();
        _activeBlueprint = null;
        _isMoving = false;
        _rotationSteps = 0;

        TryDeploy(ent, user);
    }

    private void RestoreMissingPreviews(Entity<ConstructionBlueprintComponent> ent, EntityUid user)
    {
        if (!CanUseBlueprint(user, out var gridUid))
            return;

        var anchor = CalculateAnchor(ent.Comp.Entries);
        var userCoords = Transform(user).Coordinates;

        foreach (var entry in ent.Comp.Entries)
        {
            var offset = entry.Position - anchor;

            var alreadyExists = false;
            foreach (var active in _activeGhosts)
            {
                if (Exists(active.GhostUid) &&
                    active.Prototype.ID == entry.Prototype &&
                    active.OriginalDir == entry.Direction &&
                    active.AnchorOffset.EqualsApprox(offset))
                {
                    alreadyExists = true;
                    break;
                }
            }

            if (alreadyExists)
                continue;

            if (!_proto.TryIndex<ConstructionPrototype>(entry.Prototype, out var proto))
                continue;

            if (_construction.TrySpawnGhost(proto, userCoords, entry.Direction, out var ghostUid))
            {
                _activeGhosts.Add(new ActiveBlueprintGhost(
                    ghostUid.Value,
                    proto,
                    userCoords,
                    entry.Direction,
                    offset,
                    IsDeployed: false));
            }
        }
    }


    [SubscribeLocalEvent]
    private void OnGotUnequippedHand(Entity<ConstructionBlueprintComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (_isMoving && _activeBlueprint == ent.Owner)
            CancelMovement(restoreOriginal: true);
    }

    public bool CanUseBlueprint(EntityUid user, out EntityUid gridUid)
    {
        gridUid = default;
        if (Transform(user).GridUid is not { } grid)
            return false;

        gridUid = grid;
        return true;
    }

    private bool OnConfirmPlacement(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (!_isMoving || args.State != BoundKeyState.Down)
            return false;

        if (_player.LocalEntity is not { } user ||
            !args.Coordinates.IsValid(EntityManager) ||
            !TryComp<ConstructionBlueprintComponent>(_activeBlueprint, out var bpComp))
            return false;

        var mapCoords = _transform.ToMapCoordinates(args.Coordinates);
        if (!_map.TryFindGridAt(mapCoords, out var gridUid, out var grid))
            return true;

        var localAnchor = SnapToTileGrid(_transform.ToCoordinates(gridUid, mapCoords).Position, grid);
        var rotAngle = Angle.FromDegrees(90 * _rotationSteps);

        _activeGhostUids.Clear();
        foreach (var active in _activeGhosts)
        {
            _activeGhostUids.Add(active.GhostUid);
        }

        foreach (var item in _activeGhosts)
        {
            var rotatedOffset = rotAngle.RotateVec(item.AnchorOffset);
            var targetPos = localAnchor + rotatedOffset;
            var targetCoords = new EntityCoordinates(gridUid, targetPos);
            var targetDir = RotateDirection(item.OriginalDir, _rotationSteps);

            if (!CanPlaceGhost(bpComp, item.Prototype, targetCoords, targetDir, user, gridUid, grid))
                return true;
        }

        var snapshot = new List<ActiveBlueprintGhost>(_activeGhosts);
        ClearActiveGhosts();
        _isMoving = false;

        foreach (var item in snapshot)
        {
            var rotatedOffset = rotAngle.RotateVec(item.AnchorOffset);
            var targetPos = localAnchor + rotatedOffset;
            var targetCoords = new EntityCoordinates(gridUid, targetPos);
            var targetDir = RotateDirection(item.OriginalDir, _rotationSteps);

            if (!_construction.TrySpawnGhost(item.Prototype, targetCoords, targetDir, out var newGhost))
                continue;

            _activeGhosts.Add(item with
            {
                GhostUid = newGhost.Value,
                OriginalCoords = targetCoords,
                OriginalDir = targetDir,
                AnchorOffset = rotatedOffset,
                IsDeployed = true
            });
        }

        _rotationSteps = 0;
        _popup.PopupEntity(Loc.GetString("construction-blueprint-moved"), user, user);
        return true;
    }

    private void CancelMovement(bool restoreOriginal)
    {
        _isMoving = false;
        _rotationSteps = 0;

        if (!restoreOriginal ||
            !TryComp<ConstructionBlueprintComponent>(_activeBlueprint, out var bpComp))
        {
            ClearActiveGhosts();
            return;
        }

        var remaining = new List<ActiveBlueprintGhost>(_activeGhosts.Count);
        foreach (var item in _activeGhosts)
        {
            if (!Exists(item.GhostUid))
                continue;

            if (!item.IsDeployed)
            {
                Del(item.GhostUid);
                continue;
            }

            if (!item.OriginalCoords.IsValid(EntityManager))
                continue;

            _transform.SetCoordinates(item.GhostUid, item.OriginalCoords);
            _transform.SetLocalRotation(item.GhostUid, item.OriginalDir.ToAngle());

            if (_spriteQuery.TryComp(item.GhostUid, out var sprite))
                _sprite.SetColor((item.GhostUid, sprite), bpComp.ValidGhostColor);

            remaining.Add(item);
        }

        _activeGhosts.Clear();
        _activeGhosts.AddRange(remaining);

        if (_activeGhosts.Count == 0)
            _activeBlueprint = null;
    }

    public bool TryScanAndSave(Entity<ConstructionBlueprintComponent> ent, EntityUid user)
    {
        if (!CanUseBlueprint(user, out var gridUid))
            return false;

        var entries = new List<BlueprintGhostEntry>();
        var scannedUids = new List<(EntityUid Uid, ConstructionPrototype Proto, EntityCoordinates Coords, Vector2 Pos, Direction Dir)>();
        var userMapPos = _transform.GetMapCoordinates(Transform(user));
        var query = EntityQueryEnumerator<ConstructionGhostComponent, TransformComponent>();

        while (query.MoveNext(out var ghostUid, out var ghostComp, out var ghostXform))
        {
            if (entries.Count >= ent.Comp.MaxEntries)
                break;

            if (ghostComp.Prototype == null || ghostXform.GridUid != gridUid)
                continue;

            var ghostMapPos = _transform.GetMapCoordinates(ghostXform);
            if (ghostMapPos.MapId != userMapPos.MapId ||
                (ghostMapPos.Position - userMapPos.Position).Length() > ent.Comp.ScanRadius)
                continue;

            var dir = ghostXform.LocalRotation.GetCardinalDir();
            entries.Add(new BlueprintGhostEntry
            {
                Prototype = ghostComp.Prototype.ID,
                Position = ghostXform.LocalPosition,
                Direction = dir
            });

            scannedUids.Add((ghostUid, ghostComp.Prototype, ghostXform.Coordinates, ghostXform.LocalPosition, dir));
        }

        if (entries.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("construction-blueprint-empty-scan"), user, user);
            return false;
        }

        foreach (var item in _activeGhosts)
        {
            if (!item.IsDeployed && Exists(item.GhostUid))
                Del(item.GhostUid);
        }

        _activeGhosts.Clear();

        var anchor = CalculateAnchor(entries);
        foreach (var (uid, proto, coords, pos, dir) in scannedUids)
        {
            _activeGhosts.Add(new ActiveBlueprintGhost(
                uid,
                proto,
                coords,
                dir,
                pos - anchor,
                IsDeployed: true));
        }

        _activeBlueprint = ent.Owner;
        _isMoving = false;
        _rotationSteps = 0;

        RaiseNetworkEvent(new SaveBlueprintGhostsEvent(GetNetEntity(ent), entries));
        return true;
    }

    /// <summary>
    /// Проецирует призраки строительства из чертежа на сетку станции или запускает режим их переноса под курсором.
    /// </summary>
    /// <returns>Возвращает true, если проекция или режим переноса успешно запущены.</returns>
        public bool TryDeploy(Entity<ConstructionBlueprintComponent> ent, EntityUid user)
    {
        if (!CanUseBlueprint(user, out var gridUid) || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var anchor = CalculateAnchor(ent.Comp.Entries);
        var validEntries = new List<(BlueprintGhostEntry Entry, ConstructionPrototype Proto)>();

        foreach (var entry in ent.Comp.Entries)
        {
            if (_proto.TryIndex<ConstructionPrototype>(entry.Prototype, out var proto))
                validEntries.Add((entry, proto));
        }

        if (validEntries.Count == 0)
            return false;

        var canDeployInPlace = true;
        foreach (var (entry, proto) in validEntries)
        {
            var coords = new EntityCoordinates(gridUid, entry.Position);
            if (!CanPlaceGhost(ent.Comp, proto, coords, entry.Direction, user, gridUid, grid))
            {
                canDeployInPlace = false;
                break;
            }
        }

        if (canDeployInPlace)
        {
            var spawned = 0;
            foreach (var (entry, proto) in validEntries)
            {
                var coords = new EntityCoordinates(gridUid, entry.Position);
                if (!_construction.TrySpawnGhost(proto, coords, entry.Direction, out var ghostUid))
                    continue;

                _activeGhosts.Add(new ActiveBlueprintGhost(
                    ghostUid.Value,
                    proto,
                    coords,
                    entry.Direction,
                    entry.Position - anchor,
                    IsDeployed: true));
                spawned++;
            }

            if (spawned > 0)
            {
                _activeBlueprint = ent.Owner;
                _isMoving = false;
                _rotationSteps = 0;

                _popup.PopupEntity(
                    Loc.GetString("construction-blueprint-deployed", ("count", spawned)),
                    user,
                    user);
                return true;
            }
        }

        var userCoords = Transform(user).Coordinates;
        var claimedGhosts = new HashSet<EntityUid>();

        foreach (var (entry, proto) in validEntries)
        {
            (EntityUid Uid, EntityCoordinates Coords, Direction Dir)? existingGhost = null;
            var entryCoords = new EntityCoordinates(gridUid, entry.Position);
            var entryTile = _map.CoordinatesToTile(gridUid, grid, entryCoords);

            var ghostQuery = EntityQueryEnumerator<ConstructionGhostComponent, TransformComponent>();
            while (ghostQuery.MoveNext(out var ghostUid, out var ghostComp, out var ghostXform))
            {
                if (claimedGhosts.Contains(ghostUid))
                    continue;

                if (ghostXform.GridUid == gridUid &&
                    ghostComp.Prototype?.ID == proto.ID &&
                    _map.CoordinatesToTile(gridUid, grid, ghostXform.Coordinates) == entryTile)
                {
                    existingGhost = (ghostUid, ghostXform.Coordinates, ghostXform.LocalRotation.GetCardinalDir());
                    break;
                }
            }

            if (existingGhost is { } found)
            {
                claimedGhosts.Add(found.Uid);
                _activeGhosts.Add(new ActiveBlueprintGhost(
                    found.Uid,
                    proto,
                    found.Coords,
                    found.Dir,
                    entry.Position - anchor,
                    IsDeployed: true));
                continue;
            }

            var previewUid = SpawnAttachedTo(ent.Comp.GhostPrototype, userCoords, rotation: entry.Direction.ToAngle());
            claimedGhosts.Add(previewUid);

            var newGhostComp = Comp<ConstructionGhostComponent>(previewUid);
            newGhostComp.Prototype = proto;

            if (_construction.TryGetRecipePrototype(proto.ID, out var targetProtoId) &&
                _proto.TryIndex<EntityPrototype>(targetProtoId, out var targetProto) &&
                _spriteQuery.TryComp(previewUid, out var sprite))
            {
                if (targetProto.TryComp(out IconComponent? icon, EntityManager.ComponentFactory))
                {
                    _sprite.AddBlankLayer((previewUid, sprite), 0);
                    _sprite.LayerSetSprite((previewUid, sprite), 0, icon.Icon);
                    sprite.LayerSetShader(0, "unshaded");
                    _sprite.LayerSetVisible((previewUid, sprite), 0, true);
                }
                else if (targetProto.Components.TryGetValue("Sprite", out _))
                {
                    var dummy = Spawn(targetProtoId, MapCoordinates.Nullspace);
                    var targetSprite = EnsureComp<SpriteComponent>(dummy);
                    _sprite.CopySprite((dummy, targetSprite), (previewUid, sprite));
                    Del(dummy);
                }

                _sprite.SetColor((previewUid, sprite), ent.Comp.ValidGhostColor);
            }

            _activeGhosts.Add(new ActiveBlueprintGhost(
                previewUid,
                proto,
                entryCoords,
                entry.Direction,
                entry.Position - anchor,
                IsDeployed: false));
        }

        _activeBlueprint = ent.Owner;
        _isMoving = true;
        _rotationSteps = 0;
        _popup.PopupEntity(Loc.GetString("construction-blueprint-moving"), user, user);
        return true;
    }

    private bool OnRotateClockwise(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (!_isMoving)
            return false;

        if (args.State == BoundKeyState.Down)
            RotateBlueprint(-1);

        return true;
    }

    private bool OnRotateCounterclockwise(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (!_isMoving)
            return false;

        if (args.State == BoundKeyState.Down)
            RotateBlueprint(1);

        return true;
    }

    private bool OnRotateOrCancelSecondary(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (!_isMoving || args.State != BoundKeyState.Down)
            return false;

        CancelMovement(restoreOriginal: true);
        return true;
    }

    private void RotateBlueprint(int deltaSteps)
    {
        if (!_isMoving)
            return;

        _rotationSteps = (_rotationSteps + deltaSteps) % 4;
        if (_rotationSteps < 0)
            _rotationSteps += 4;
    }

    private bool CanPlaceGhost(
        ConstructionBlueprintComponent bpComp,
        ConstructionPrototype prototype,
        EntityCoordinates loc,
        Direction dir,
        EntityUid user,
        EntityUid gridUid,
        MapGridComponent grid)
    {
        var targetMapPos = _transform.ToMapCoordinates(loc);
        var userMapPos = _transform.GetMapCoordinates(Transform(user));

        if (targetMapPos.MapId != userMapPos.MapId ||
            (targetMapPos.Position - userMapPos.Position).Length() > bpComp.MaxGhostRange)
            return false;

        var predicate = _construction.GetPredicate(prototype.CanBuildInImpassable, targetMapPos);
        if (!_examine.InRangeUnOccluded(user, loc, bpComp.MaxGhostRange, predicate: predicate))
            return false;

        var targetTile = _map.CoordinatesToTile(gridUid, grid, loc);
        var ghostQuery = EntityQueryEnumerator<ConstructionGhostComponent, TransformComponent>();
        while (ghostQuery.MoveNext(out var ghostUid, out _, out var ghostXform))
        {
            if (ghostXform.GridUid != gridUid)
                continue;

            if (_activeGhostUids.Contains(ghostUid))
                continue;

            if (_map.CoordinatesToTile(gridUid, grid, ghostXform.Coordinates) == targetTile)
                return false;
        }

        if (!prototype.CanBuildInImpassable)
        {
            var tileRef = _map.GetTileRef(gridUid, grid, loc);
            if (tileRef.Tile.IsEmpty || _turf.IsTileBlocked(tileRef, CollisionGroup.Impassable))
                return false;
        }

        foreach (var condition in prototype.Conditions)
        {
            if (!condition.Condition(user, loc, dir))
                return false;
        }

        return true;
    }

    private void ClearActiveGhosts()
    {
        foreach (var item in _activeGhosts)
        {
            if (Exists(item.GhostUid))
                Del(item.GhostUid);
        }

        _activeGhosts.Clear();
    }

    private void CleanupDeletedGhosts()
    {
        _activeGhosts.RemoveAll(g => !Exists(g.GhostUid));
    }

    private static Vector2 CalculateAnchor(List<BlueprintGhostEntry> entries)
    {
        if (entries.Count == 0)
            return Vector2.Zero;

        var sum = Vector2.Zero;
        foreach (var entry in entries)
        {
            sum += entry.Position;
        }

        var avg = sum / entries.Count;
        return new Vector2(MathF.Floor(avg.X) + 0.5f, MathF.Floor(avg.Y) + 0.5f);
    }

    private static Vector2 SnapToTileGrid(Vector2 localPos, MapGridComponent grid)
    {
        var halfTile = grid.TileSize * 0.5f;
        var tileX = MathF.Floor(localPos.X / grid.TileSize) * grid.TileSize + halfTile;
        var tileY = MathF.Floor(localPos.Y / grid.TileSize) * grid.TileSize + halfTile;
        return new Vector2(tileX, tileY);
    }

    private static Direction RotateDirection(Direction dir, int steps)
    {
        var angle = dir.ToAngle() + Angle.FromDegrees(90 * steps);
        return angle.GetCardinalDir();
    }
}
