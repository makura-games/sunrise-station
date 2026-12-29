using System.Numerics;
using Content.Client.Construction;
using Content.Shared._Sunrise.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Hands;
using Content.Shared.Input;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Input; 
using Robust.Shared.Input.Binding;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Construction;

/// <summary>
/// Клиентская система сканирования, проецирования и интерактивного переноса призраков строительства по инженерному чертежу.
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

    private static readonly Color ValidGhostColor = new(48, 255, 48, 128);
    private static readonly Color InvalidGhostColor = new(255, 48, 48, 128);

    private EntityUid? _activeBlueprint;
    private readonly List<ActiveBlueprintGhost> _activeGhosts = new();
    private int _rotationSteps;
    private bool _isMoving;

    private readonly record struct ActiveBlueprintGhost(
        EntityUid GhostUid,
        ConstructionPrototype Prototype,
        Vector2 OriginalPos,
        Direction OriginalDir,
        Vector2 AnchorOffset);

    public override void Initialize()
    {
        base.Initialize();

        CommandBinds.Builder
            .Bind(EngineKeyFunctions.Use, new PointerInputCmdHandler(OnConfirmPlacement))
            .Bind(EngineKeyFunctions.UseSecondary, new PointerInputCmdHandler(OnRotateOrCancelSecondary))
            .Bind(ContentKeyFunctions.RotateObjectClockwise, InputCmdHandler.FromDelegate(_ => RotateBlueprint(1)))
            .Bind(ContentKeyFunctions.RotateObjectCounterclockwise, InputCmdHandler.FromDelegate(_ => RotateBlueprint(-1)))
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

        if (!Exists(_activeBlueprint) || _player.LocalEntity is not { } user)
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

            var canBuild = hasGrid && CanPlaceGhost(item.Prototype, targetCoords, targetDir, user, gridUid, grid!);

            if (TryComp<SpriteComponent>(item.GhostUid, out var sprite))
                _sprite.SetColor((item.GhostUid, sprite), canBuild ? ValidGhostColor : InvalidGhostColor);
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
                CancelMovement(restoreOriginal: true);
            else
                StartMovement(user);

            return;
        }

        ClearActiveGhosts();
        TryDeploy(ent, user);
    }

    [SubscribeLocalEvent]
    private void OnGotUnequippedHand(Entity<ConstructionBlueprintComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (_isMoving && _activeBlueprint == ent.Owner)
            CancelMovement(restoreOriginal: true);
    }

    /// <summary>
    /// Проверяет, может ли игрок взаимодействовать с чертежом на текущей сетке станции.
    /// </summary>
    /// <returns>Возвращает true, если игрок находится на сетке станции.</returns>
    public bool CanUseBlueprint(EntityUid user, out EntityUid gridUid)
    {
        gridUid = default;
        if (Transform(user).GridUid is not { } grid)
            return false;

        gridUid = grid;
        return true;
    }

    /// <summary>
    /// Сканирует призраки строительства в радиусе <see cref="ConstructionBlueprintComponent.ScanRadius"/> и отправляет их на сервер.
    /// </summary>
    /// <returns>Возвращает true, если найден хотя бы один призрак для отправки.</returns>
    public bool TryScanAndSave(Entity<ConstructionBlueprintComponent> ent, EntityUid user)
    {
        if (!CanUseBlueprint(user, out var gridUid))
            return false;

        var entries = new List<BlueprintGhostEntry>();
        var userMapPos = _transform.GetMapCoordinates(Transform(user));
        var query = EntityQueryEnumerator<ConstructionGhostComponent, TransformComponent>();

        while (query.MoveNext(out _, out var ghostComp, out var ghostXform))
        {
            if (entries.Count >= ent.Comp.MaxEntries)
                break;

            if (ghostComp.Prototype == null || ghostXform.GridUid != gridUid)
                continue;

            var ghostMapPos = _transform.GetMapCoordinates(ghostXform);
            if (ghostMapPos.MapId != userMapPos.MapId ||
                (ghostMapPos.Position - userMapPos.Position).Length() > ent.Comp.ScanRadius)
                continue;

            entries.Add(new BlueprintGhostEntry
            {
                Prototype = ghostComp.Prototype.ID,
                Position = ghostXform.LocalPosition,
                Direction = ghostXform.LocalRotation.GetCardinalDir()
            });
        }

        if (entries.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("construction-blueprint-empty-scan"), user, user);
            return false;
        }

        RaiseNetworkEvent(new SaveBlueprintGhostsEvent(GetNetEntity(ent), entries));
        return true;
    }

    /// <summary>
    /// Проецирует все сохранённые в чертеже призраки строительства по исходным координатам на текущей сетке станции.
    /// </summary>
    /// <returns>Возвращает true, если проекция выполнена.</returns>
    public bool TryDeploy(Entity<ConstructionBlueprintComponent> ent, EntityUid user)
    {
        if (!CanUseBlueprint(user, out var gridUid))
            return false;

        var anchor = CalculateAnchor(ent.Comp.Entries);
        var spawned = 0;

        foreach (var entry in ent.Comp.Entries)
        {
            if (!_proto.TryIndex<ConstructionPrototype>(entry.Prototype, out var proto))
                continue;

            var coords = new EntityCoordinates(gridUid, entry.Position);
            if (!_construction.TrySpawnGhost(proto, coords, entry.Direction, out var ghostUid))
                continue;

            _activeGhosts.Add(new ActiveBlueprintGhost(
                ghostUid.Value,
                proto,
                entry.Position,
                entry.Direction,
                entry.Position - anchor));
            spawned++;
        }

        _activeBlueprint = spawned > 0 ? ent.Owner : null;
        _isMoving = false;
        _rotationSteps = 0;

        _popup.PopupEntity(
            Loc.GetString("construction-blueprint-deployed", ("count", spawned)),
            user,
            user);

        return true;
    }

    private void StartMovement(EntityUid user)
    {
        _isMoving = true;
        _rotationSteps = 0;
        _popup.PopupEntity(Loc.GetString("construction-blueprint-moving"), user, user);
    }

    private void CancelMovement(bool restoreOriginal)
    {
        _isMoving = false;
        _rotationSteps = 0;

        if (!restoreOriginal || _player.LocalEntity is not { } user || !CanUseBlueprint(user, out var gridUid))
        {
            ClearActiveGhosts();
            return;
        }

        foreach (var item in _activeGhosts)
        {
            if (!Exists(item.GhostUid))
                continue;

            _transform.SetCoordinates(item.GhostUid, new EntityCoordinates(gridUid, item.OriginalPos));
            _transform.SetLocalRotation(item.GhostUid, item.OriginalDir.ToAngle());

            if (TryComp<SpriteComponent>(item.GhostUid, out var sprite))
                _sprite.SetColor((item.GhostUid, sprite), ValidGhostColor);
        }
    }

    private bool OnConfirmPlacement(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (!_isMoving || args.State != BoundKeyState.Down)
            return false;

        if (_player.LocalEntity is not { } user || !args.Coordinates.IsValid(EntityManager))
            return false;

        var mapCoords = _transform.ToMapCoordinates(args.Coordinates);
        if (!_map.TryFindGridAt(mapCoords, out var gridUid, out var grid))
        {
            ClearActiveGhosts();
            _isMoving = false;
            _rotationSteps = 0;
            return true;
        }

        var localAnchor = SnapToTileGrid(_transform.ToCoordinates(gridUid, mapCoords).Position, grid);
        var rotAngle = Angle.FromDegrees(90 * _rotationSteps);
        var snapshot = new List<ActiveBlueprintGhost>(_activeGhosts);

        ClearActiveGhosts();
        _isMoving = false;

        foreach (var item in snapshot)
        {
            var rotatedOffset = rotAngle.RotateVec(item.AnchorOffset);
            var targetPos = localAnchor + rotatedOffset;
            var targetCoords = new EntityCoordinates(gridUid, targetPos);
            var targetDir = RotateDirection(item.OriginalDir, _rotationSteps);

            if (!CanPlaceGhost(item.Prototype, targetCoords, targetDir, user, gridUid, grid))
                continue;

            if (!_construction.TrySpawnGhost(item.Prototype, targetCoords, targetDir, out var newGhost))
                continue;

            _activeGhosts.Add(item with
            {
                GhostUid = newGhost.Value,
                OriginalPos = targetPos,
                OriginalDir = targetDir
            });
        }

        _rotationSteps = 0;
        _popup.PopupEntity(Loc.GetString("construction-blueprint-moved"), user, user);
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
        ConstructionPrototype prototype,
        EntityCoordinates loc,
        Direction dir,
        EntityUid user,
        EntityUid gridUid,
        MapGridComponent grid)
    {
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

