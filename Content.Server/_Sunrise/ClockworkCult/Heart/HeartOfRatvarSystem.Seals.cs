using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Warps;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

public sealed partial class HeartOfRatvarSystem
{
    private readonly HashSet<ClockworkPartType> _presentPartTypes = new();

    private void InitializeSeals()
    {
        SubscribeLocalEvent<HeartOfRatvarComponent, DragDropTargetEvent>(OnHeartDragDropTarget);
        SubscribeLocalEvent<HeartOfRatvarComponent, InteractUsingEvent>(OnHeartInteractUsing);
        SubscribeLocalEvent<HeartOfRatvarComponent, InstallHeartPartDoAfterEvent>(OnHeartInstallPartDoAfter);
        SubscribeLocalEvent<HeartOfRatvarComponent, DestructionEventArgs>(OnHeartDestruction);
    }

    private void SpawnCelestialParts(EntityCoordinates heartCoords, HeartOfRatvarComponent heart)
    {
        var stationGrid = _transform.GetGrid(heartCoords);
        var stationGrids = new HashSet<EntityUid>();
        if (stationGrid != null)
        {
            stationGrids.Add(stationGrid.Value);
        }
        else
        {
            _ruleSystem.CollectStationGrids(stationGrids);
        }

        var pressurizedFar = new List<EntityCoordinates>();
        var fallbackFar = new List<EntityCoordinates>();
        var pressurizedNear = new List<EntityCoordinates>();
        var fallbackNear = new List<EntityCoordinates>();

        var warpQuery = EntityQueryEnumerator<WarpPointComponent, TransformComponent>();
        while (warpQuery.MoveNext(out _, out var warp, out var warpXform))
        {
            if (!_ruleSystem.IsValidStationRitualPoint(warp, warpXform, stationGrids, out var hasSafeAtmos) ||
                !IsFreePartPoint(warpXform))
                continue;

            var dist = (warpXform.Coordinates.Position - heartCoords.Position).Length();
            if (dist > heart.PartSpawnDistance)
            {
                if (hasSafeAtmos)
                    pressurizedFar.Add(warpXform.Coordinates);
                else
                    fallbackFar.Add(warpXform.Coordinates);
            }
            else
            {
                if (hasSafeAtmos)
                    pressurizedNear.Add(warpXform.Coordinates);
                else
                    fallbackNear.Add(warpXform.Coordinates);
            }
        }

        _random.Shuffle(pressurizedFar);
        _random.Shuffle(pressurizedNear);
        _random.Shuffle(fallbackFar);
        _random.Shuffle(fallbackNear);

        var warpPoints = new List<EntityCoordinates>(pressurizedFar.Count + pressurizedNear.Count + fallbackFar.Count + fallbackNear.Count);
        warpPoints.AddRange(pressurizedFar);
        if (warpPoints.Count < 3)
            warpPoints.AddRange(pressurizedNear);
        if (warpPoints.Count < 3)
            warpPoints.AddRange(fallbackFar);
        if (warpPoints.Count < 3)
            warpPoints.AddRange(fallbackNear);

        if (warpPoints.Count < 3)
            AddReachablePartPoints(heartCoords, heart.PartSpawnDistance, warpPoints);

        if (warpPoints.Count == 0)
            return;

        Spawn(heart.SealDialPrototype, warpPoints[0]);
        Spawn(heart.SealUpperPrototype, warpPoints[1 % warpPoints.Count]);
        Spawn(heart.SealLowerPrototype, warpPoints[2 % warpPoints.Count]);
    }

    private bool IsFreePartPoint(TransformComponent xform)
    {
        return xform.GridUid is { } uid && _gridQuery.TryComp(uid, out var grid) &&
               _ruleSystem.IsFreeRitualTile(uid, grid, _maps.CoordinatesToTile(uid, grid, xform.Coordinates));
    }

    /// <summary>Ищет ближайшие к заданным смещениям клетки, до которых есть путь от границы Сердца.</summary>
    private void AddReachablePartPoints(EntityCoordinates origin, float distance, List<EntityCoordinates> points)
    {
        var uid = origin.EntityId;
        if (!_gridQuery.TryComp(uid, out var grid))
            return;

        var center = _maps.CoordinatesToTile(uid, grid, origin);
        var limit = Math.Max(2, (int) MathF.Ceiling(distance / grid.TileSize));
        var visited = new HashSet<Vector2i>();
        var queue = new Queue<Vector2i>();
        var reachable = new List<EntityCoordinates>();
        foreach (var offset in ClockworkCultRuleSystem.HeartExitOffsets)
            queue.Enqueue(offset);

        while (queue.TryDequeue(out var offset))
        {
            var radius = Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y));
            if (radius < 2 || radius > limit || !visited.Add(offset) ||
                !_ruleSystem.IsFreeRitualTile(uid, grid, center + offset))
                continue;

            reachable.Add(_maps.GridTileToLocal(uid, grid, center + offset));
            queue.Enqueue(offset + new Vector2i(1, 0));
            queue.Enqueue(offset + new Vector2i(-1, 0));
            queue.Enqueue(offset + new Vector2i(0, 1));
            queue.Enqueue(offset + new Vector2i(0, -1));
        }

        reachable.RemoveAll(points.Contains);
        ReadOnlySpan<Vector2> directions = [-Vector2.UnitX, Vector2.UnitX, Vector2.UnitY];
        while (points.Count < 3 && reachable.Count > 0)
        {
            var desired = origin.Position + directions[points.Count] * distance;
            var best = reachable.MinBy(p => Vector2.DistanceSquared(p.Position, desired));
            points.Add(best);
            reachable.Remove(best);
        }
    }

    /// <summary>
    /// Возвращает потерянные детали на станцию и восстанавливает удалённые детали оставшихся печатей.
    /// </summary>
    public void CheckPartsStationBounds()
    {
        var anyParts = EntityQueryEnumerator<ClockworkPartComponent>();
        if (!anyParts.MoveNext(out _, out _) &&
            _ruleSystem.GetRule() is not { Stage: ClockworkCultStage.BreakSeals, ActiveHeart: not null })
            return;

        _stationGridsBuffer.Clear();
        _ruleSystem.CollectStationGrids(_stationGridsBuffer);

        // Фолбэк для тестовых карт без StationDataComponent: считаем валидным грид активного Сердца.
        if (_stationGridsBuffer.Count == 0)
        {
            var heartQuery = EntityQueryEnumerator<HeartOfRatvarComponent, TransformComponent>();
            while (heartQuery.MoveNext(out _, out _, out var heartXform))
            {
                if (heartXform.GridUid is { } heartGrid)
                    _stationGridsBuffer.Add(heartGrid);
            }
        }

        if (_stationGridsBuffer.Count == 0)
            return;

        var returnedAny = RestoreMissingCelestialParts();
        var partQuery = EntityQueryEnumerator<ClockworkPartComponent, TransformComponent>();
        while (partQuery.MoveNext(out var uid, out _, out var xform))
        {
            if (Paused(uid) || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                continue;
            if (xform.GridUid is { } partGrid && _stationGridsBuffer.Contains(partGrid) &&
                _gridQuery.TryComp(partGrid, out var grid))
            {
                var coords = _transform.ToCoordinates(partGrid, _transform.GetMapCoordinates(uid, xform));
                if (!_placement.IsEmptyOrSpaceTile(partGrid, grid, _maps.CoordinatesToTile(partGrid, grid, coords)))
                    continue;
            }

            if (!TryPickStationReturnCoords(out var returnCoords))
                continue;

            if (_container.TryGetContainingContainer((uid, xform, null), out var containing))
            {
                if (!_container.Remove(uid, containing, force: true, destination: returnCoords))
                    continue;
            }
            else
            {
                _transform.SetCoordinates(uid, returnCoords);
            }
            if (_physicsQuery.TryGetComponent(uid, out var physics))
            {
                _physics.SetLinearVelocity(uid, Vector2.Zero, body: physics);
                _physics.SetAngularVelocity(uid, 0f, body: physics);
            }

            returnedAny = true;
        }

        if (returnedAny)
            _pointers.RefreshActive();
    }

    private bool RestoreMissingCelestialParts()
    {
        var rule = _ruleSystem.GetRule();
        if (rule is not { Stage: ClockworkCultStage.BreakSeals, ActiveHeart: { } heartUid } ||
            IsRitualUnavailable(heartUid) || Paused(heartUid) ||
            !_heartQuery.TryComp(heartUid, out var heart))
            return false;

        _presentPartTypes.Clear();
        var query = EntityQueryEnumerator<ClockworkPartComponent>();
        while (query.MoveNext(out _, out var part))
            _presentPartTypes.Add(part.PartType);

        var restoredAny = false;
        foreach (var type in ClockworkParts.Types)
        {
            var required = type switch
            {
                ClockworkPartType.Dial => heart.CurseDial,
                ClockworkPartType.Upper => heart.CurseUpper,
                ClockworkPartType.Lower => heart.CurseLower,
                _ => false,
            };
            if (!required || _presentPartTypes.Contains(type) || !TryPickStationReturnCoords(out var coords))
                continue;

            var prototype = type switch
            {
                ClockworkPartType.Dial => heart.SealDialPrototype,
                ClockworkPartType.Upper => heart.SealUpperPrototype,
                ClockworkPartType.Lower => heart.SealLowerPrototype,
                _ => throw new ArgumentOutOfRangeException(nameof(type)),
            };
            Spawn(prototype, coords);
            restoredAny = true;
        }
        return restoredAny;
    }

    private bool TryPickStationReturnCoords(out EntityCoordinates coords)
    {
        _warpPointsBuffer.Clear();
        var fallbackPoints = new List<EntityCoordinates>();
        var warpQuery = EntityQueryEnumerator<WarpPointComponent, TransformComponent>();
        while (warpQuery.MoveNext(out _, out var warp, out var warpXform))
        {
            if (!_ruleSystem.IsValidStationRitualPoint(warp, warpXform, _stationGridsBuffer, out var hasSafeAtmos) ||
                !IsFreePartPoint(warpXform))
                continue;

            if (hasSafeAtmos)
                _warpPointsBuffer.Add(warpXform.Coordinates);
            else
                fallbackPoints.Add(warpXform.Coordinates);
        }

        if (_warpPointsBuffer.Count > 0)
        {
            coords = _random.Pick(_warpPointsBuffer);
            return true;
        }

        if (fallbackPoints.Count > 0)
        {
            coords = _random.Pick(fallbackPoints);
            return true;
        }

        var heartQuery = EntityQueryEnumerator<HeartOfRatvarComponent, TransformComponent>();
        while (heartQuery.MoveNext(out _, out var heart, out var heartXform))
        {
            if (heartXform.GridUid is not { } uid || !_stationGridsBuffer.Contains(uid))
                continue;

            AddReachablePartPoints(heartXform.Coordinates, heart.PartSpawnDistance, _warpPointsBuffer);
            if (_warpPointsBuffer.Count == 0)
                continue;

            coords = _random.Pick(_warpPointsBuffer);
            return true;
        }

        coords = default;
        return false;
    }

    private void OnHeartDragDropTarget(Entity<HeartOfRatvarComponent> heart, ref DragDropTargetEvent args)
    {
        if (args.Handled)
            return;

        if (!_partQuery.TryGetComponent(args.Dragged, out var part) || part.PartType != ClockworkPartType.Dial)
            return;

        if (TryStartInstallPart(heart, (args.Dragged, part), args.User))
            args.Handled = true;
    }

    private void OnHeartInteractUsing(Entity<HeartOfRatvarComponent> heart, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (_partQuery.TryGetComponent(args.Used, out var part))
        {
            if (TryStartInstallPart(heart, (args.Used, part), args.User))
                args.Handled = true;
            return;
        }

        if (_shardQuery.HasComponent(args.Used))
        {
            if (TryActivateArkWithShard(heart, args.Used, args.User))
                args.Handled = true;
        }
    }

    /// <summary>
    /// Запускает DoAfter-установку небесной детали в Сердце Ратвара.
    /// </summary>
    public bool TryStartInstallPart(Entity<HeartOfRatvarComponent> heart, Entity<ClockworkPartComponent> part, EntityUid user)
    {
        if (!CanStartInstallPart(heart, part, user))
            return false;

        return DoStartInstallPart(heart, part, user);
    }

    /// <summary>
    /// Проверяет порядок и условия установки небесной детали в Сердце Ратвара.
    /// </summary>
    public bool CanStartInstallPart(Entity<HeartOfRatvarComponent> heart, Entity<ClockworkPartComponent> part, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        if (IsRitualUnavailable(heart.Owner) || IsRitualUnavailable(part.Owner))
            return false;

        switch (part.Comp.PartType)
        {
            case ClockworkPartType.Dial:
                if (!heart.Comp.CurseDial)
                {
                    if (!quiet)
                        _popup.PopupEntity(Loc.GetString("clockwork-seal-already-broken"), heart.Owner, user, PopupType.MediumCaution);
                    return false;
                }

                if (_xformQuery.TryGetComponent(heart.Owner, out var heartXform) &&
                    _xformQuery.TryGetComponent(part.Owner, out var partXform) &&
                    !_transform.InRange(partXform.Coordinates, heartXform.Coordinates, heart.Comp.DialInstallRange))
                {
                    return false;
                }
                return true;

            case ClockworkPartType.Upper:
                if (heart.Comp.CurseDial)
                {
                    if (!quiet)
                        _popup.PopupEntity(Loc.GetString("clockwork-heart-dial-required"), heart.Owner, user, PopupType.MediumCaution);
                    return false;
                }

                if (!heart.Comp.CurseUpper)
                {
                    if (!quiet)
                        _popup.PopupEntity(Loc.GetString("clockwork-seal-already-broken"), heart.Owner, user, PopupType.MediumCaution);
                    return false;
                }
                return true;

            case ClockworkPartType.Lower:
                if (heart.Comp.CurseDial)
                {
                    if (!quiet)
                        _popup.PopupEntity(Loc.GetString("clockwork-heart-dial-required"), heart.Owner, user, PopupType.MediumCaution);
                    return false;
                }

                if (!heart.Comp.CurseLower)
                {
                    if (!quiet)
                        _popup.PopupEntity(Loc.GetString("clockwork-seal-already-broken"), heart.Owner, user, PopupType.MediumCaution);
                    return false;
                }
                return true;

            default:
                return false;
        }
    }

    private bool DoStartInstallPart(Entity<HeartOfRatvarComponent> heart, Entity<ClockworkPartComponent> part, EntityUid user)
    {
        var doAfterArgs = new DoAfterArgs(
            EntityManager,
            user,
            part.Comp.InstallDelay,
            new InstallHeartPartDoAfterEvent(),
            heart.Owner,
            target: heart.Owner,
            used: part.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = part.Comp.PartType != ClockworkPartType.Dial,
            DistanceThreshold = part.Comp.PartType == ClockworkPartType.Dial ? heart.Comp.DialInstallRange : null,
            DuplicateCondition = DuplicateConditions.None,
        };

        if (!_doAfter.TryStartDoAfter(doAfterArgs))
            return false;

        _popup.PopupEntity(Loc.GetString("clockwork-heart-install-part-doafter"), heart.Owner, user);
        return true;
    }

    private void OnHeartInstallPartDoAfter(Entity<HeartOfRatvarComponent> heart, ref InstallHeartPartDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used == null)
            return;

        if (!_partQuery.TryGetComponent(args.Used.Value, out var part))
            return;

        args.Handled = TryCompleteInstallPart(heart, (args.Used.Value, part), args.User);
    }

    /// <summary>
    /// Завершает установку небесной детали в Сердце Ратвара после проверки условий.
    /// </summary>
    public bool TryCompleteInstallPart(Entity<HeartOfRatvarComponent> heart, Entity<ClockworkPartComponent> part, EntityUid user)
    {
        if (!CanStartInstallPart(heart, part, user))
            return false;

        DoInstallPart(heart, part, user);
        return true;
    }

    private void DoInstallPart(Entity<HeartOfRatvarComponent> heart, Entity<ClockworkPartComponent> part, EntityUid user)
    {
        var partType = part.Comp.PartType;
        var curTime = _timing.CurTime;

        switch (partType)
        {
            case ClockworkPartType.Dial:
                heart.Comp.CurseDial = false;
                heart.Comp.NextPulse = curTime + heart.Comp.PulseInterval;
                heart.Comp.NextTick = curTime + heart.Comp.TickInterval;
                break;
            case ClockworkPartType.Upper:
                heart.Comp.CurseUpper = false;
                break;
            case ClockworkPartType.Lower:
                heart.Comp.CurseLower = false;
                break;
        }

        DirtyFields(heart.Owner, heart.Comp, null, nameof(HeartOfRatvarComponent.CurseDial), nameof(HeartOfRatvarComponent.CurseUpper), nameof(HeartOfRatvarComponent.CurseLower));
        QueueDel(part.Owner);

        _audio.PlayPvs(heart.Comp.PartInstallSound, heart.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-heart-part-installed"), heart.Owner, user);

        var remaining = heart.Comp.TotalCurses;
        var rule = _ruleSystem.GetRule();
        if (rule != null)
        {
            rule.RemainingSeals = remaining;
            if (partType == ClockworkPartType.Dial)
                _ruleSystem.ForceCrewReveal(rule);
        }

        if (remaining > 0)
        {
            _ruleSystem.NotifyCultists(Loc.GetString("clockwork-seals-remaining", ("count", remaining)));
        }
        else
        {
            if (rule != null && rule.Stage < ClockworkCultStage.NeedsSummoning)
                rule.Stage = ClockworkCultStage.NeedsSummoning;

            _ruleSystem.NotifyCultists(Loc.GetString("clockwork-all-seals-broken"));
        }

        _pointers.RefreshActive();
    }

    private void OnHeartDestruction(Entity<HeartOfRatvarComponent> ent, ref DestructionEventArgs args)
    {
        StopHeartSounds(ent.Comp);
        _audio.PlayPvs(ent.Comp.DestroySound, Transform(ent.Owner).Coordinates);

        if (RollbackLostRitual(ent.Owner))
        {
            _chat.DispatchGlobalAnnouncement(
                Loc.GetString("clockwork-heart-destroyed-announcement"),
                sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
                playDefault: true,
                colorOverride: Color.Gold);
        }
    }
}
