using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.Pinpointer;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.Interaction;
using Content.Shared.Pinpointer;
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

        SubscribeLocalEvent<ClockworkPinpointerComponent, ActivateInWorldEvent>(
            OnPinpointerActivate,
            before: new[] { typeof(PinpointerSystem) });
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
            if (!_ruleSystem.IsValidStationRitualPoint(warp, warpXform, stationGrids, out var hasSafeAtmos))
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

        var pos1 = warpPoints.Count > 0 ? warpPoints[0] : heartCoords.Offset(new Vector2(-heart.PartSpawnDistance, 0));
        var pos2 = warpPoints.Count > 1 ? warpPoints[1] : heartCoords.Offset(new Vector2(heart.PartSpawnDistance, 0));
        var pos3 = warpPoints.Count > 2 ? warpPoints[2] : heartCoords.Offset(new Vector2(0, heart.PartSpawnDistance));

        Spawn(heart.SealDialPrototype, pos1);
        Spawn(heart.SealUpperPrototype, pos2);
        Spawn(heart.SealLowerPrototype, pos3);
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

            if (xform.GridUid is { } partGrid && _stationGridsBuffer.Contains(partGrid))
                continue;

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
            UpdateAllPinpointers();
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
            if (!_ruleSystem.IsValidStationRitualPoint(warp, warpXform, _stationGridsBuffer, out var hasSafeAtmos))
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
        if (heartQuery.MoveNext(out _, out _, out var heartXform) && heartXform.GridUid != null)
        {
            coords = heartXform.Coordinates;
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
                _ruleSystem.CheckCrewReveal(rule, _ruleSystem.GetAliveCultistsCount(), force: true);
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

        UpdateAllPinpointers();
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

    private void OnPinpointerActivate(Entity<ClockworkPinpointerComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        // Всегда перехватываем активацию (даже для не-культистов), чтобы клик не проваливался в ванильный PinpointerSystem.
        args.Handled = true;
        TryCyclePinpointerMode(ent, args.User);
    }

    /// <summary>
    /// Переключает компас на следующую ритуальную зону или оставшуюся небесную печать.
    /// </summary>
    public bool TryCyclePinpointerMode(Entity<ClockworkPinpointerComponent> ent, EntityUid user)
    {
        if (!CanCyclePinpointerMode(ent, user))
            return false;

        DoCyclePinpointerMode(ent, user);
        return true;
    }

    /// <summary>
    /// Проверяет, может ли пользователь переключить режим заводного указателя.
    /// </summary>
    public bool CanCyclePinpointerMode(Entity<ClockworkPinpointerComponent> ent, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        return _pinpointerQuery.HasComponent(ent.Owner);
    }

    private void DoCyclePinpointerMode(Entity<ClockworkPinpointerComponent> ent, EntityUid user)
    {
        if (!_pinpointerQuery.TryGetComponent(ent.Owner, out var pinpointer))
            return;

        var rule = _ruleSystem.GetRule();
        if (rule?.Stage == ClockworkCultStage.NeedHeart)
        {
            DoCycleRitualZone(ent, pinpointer, user, rule);
            return;
        }

        ent.Comp.RitualZoneIndex = -1;
        ent.Comp.RitualTarget = null;
        _pinpointer.SetTargetName((ent.Owner, pinpointer), null);
        if (rule?.Stage != ClockworkCultStage.BreakSeals)
        {
            ClearPinpointer(ent, pinpointer);
            _popup.PopupEntity(Loc.GetString("clockwork-pinpointer-no-current-targets"), ent.Owner, user);
            return;
        }

        // Первое нажатие начинает с Dial (индекс 0), последующие циклически переключают Dial -> Upper -> Lower.
        var startIndex = ent.Comp.ModeInitialized
            ? (Array.IndexOf(PinpointerModes, ent.Comp.TargetMode) + 1) % PinpointerModes.Length
            : 0;

        for (var i = 0; i < PinpointerModes.Length; i++)
        {
            var candidateMode = PinpointerModes[(startIndex + i) % PinpointerModes.Length];
            var target = FindPartByType(ent.Owner, candidateMode);
            if (target == null)
                continue;

            ent.Comp.TargetMode = candidateMode;
            ent.Comp.ModeInitialized = true;

            _pinpointer.SetActive((ent.Owner, pinpointer), true);
            if (pinpointer.Target == target)
                _pinpointer.SetTarget((ent.Owner, pinpointer), null);
            _pinpointer.SetTarget((ent.Owner, pinpointer), target);
            SyncPinpointerAppearance(ent.Owner, pinpointer);
            var source = _transform.GetMapCoordinates(user);
            var destination = _transform.GetMapCoordinates(target.Value);
            var message = source.MapId == destination.MapId
                ? Loc.GetString("clockwork-pinpointer-target-distance",
                    ("part", Name(target.Value)),
                    ("distance", (int) MathF.Round(Vector2.Distance(source.Position, destination.Position))))
                : Loc.GetString(GetPinpointerModeLocKey(candidateMode));
            _popup.PopupEntity(message, ent.Owner, user);
            return;
        }

        ent.Comp.ModeInitialized = false;
        _pinpointer.SetTarget((ent.Owner, pinpointer), null);
        _pinpointer.SetActive((ent.Owner, pinpointer), false);
        SyncPinpointerAppearance(ent.Owner, pinpointer);
        _popup.PopupEntity(Loc.GetString("clockwork-pinpointer-no-targets"), ent.Owner, user);
    }

    private void DoCycleRitualZone(Entity<ClockworkPinpointerComponent> ent, PinpointerComponent pinpointer,
        EntityUid user, ClockworkCultRuleComponent rule)
    {
        _ruleSystem.RefreshRitualZones(rule);
        ent.Comp.ModeInitialized = false;
        var source = _transform.GetMapCoordinates(user);
        var count = rule.RitualZones.Count;
        for (var step = 1; step <= count; step++)
        {
            var index = (ent.Comp.RitualZoneIndex + step) % count;
            var zone = rule.RitualZones[index];
            if (!_ruleSystem.IsRitualZoneAvailable(zone.Coords, rule))
                continue;
            var target = _transform.ToMapCoordinates(zone.Coords);
            if (target.MapId != source.MapId)
                continue;

            ent.Comp.RitualZoneIndex = index;
            ent.Comp.RitualTarget = zone.Coords;
            _pinpointer.SetTarget((ent.Owner, pinpointer), null);
            _pinpointer.SetTargetName((ent.Owner, pinpointer), zone.Name);
            _pinpointer.SetActive((ent.Owner, pinpointer), true);
            SyncPinpointerAppearance(ent.Owner, pinpointer);
            var inside = _ruleSystem.IsInRitualZone(zone.Coords, Transform(user).Coordinates, rule);
            _popup.PopupEntity(Loc.GetString(inside ? "clockwork-pinpointer-zone-inside" : "clockwork-pinpointer-zone",
                ("zone", zone.Name), ("distance", (int) MathF.Round(Vector2.Distance(source.Position, target.Position)))),
                ent.Owner, user);
            return;
        }

        ClearPinpointer(ent, pinpointer);
        _popup.PopupEntity(Loc.GetString("clockwork-pinpointer-no-ritual-zones"), ent.Owner, user);
    }

    private void ClearPinpointer(Entity<ClockworkPinpointerComponent> ent, PinpointerComponent pinpointer)
    {
        ent.Comp.ModeInitialized = false;
        ent.Comp.RitualZoneIndex = -1;
        ent.Comp.RitualTarget = null;
        _pinpointer.SetTargetName((ent.Owner, pinpointer), null);
        _pinpointer.SetTarget((ent.Owner, pinpointer), null);
        _pinpointer.SetActive((ent.Owner, pinpointer), false);
        SyncPinpointerAppearance(ent.Owner, pinpointer);
    }

    /// <summary>
    /// Ищет ближайшую небесную деталь заданного типа на той же карте.
    /// </summary>
    public EntityUid? FindPartByType(EntityUid sourceUid, ClockworkPartType partType)
    {
        if (!_xformQuery.TryGetComponent(sourceUid, out var sourceXform))
            return null;

        var mapId = sourceXform.MapID;
        var sourceWorldPos = _transform.GetWorldPosition(sourceXform);

        EntityUid? nearest = null;
        var nearestDistSq = float.MaxValue;

        var query = EntityQueryEnumerator<ClockworkPartComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var part, out var xform))
        {
            if (part.PartType != partType ||
                xform.MapID != mapId ||
                TerminatingOrDeleted(uid) ||
                EntityManager.IsQueuedForDeletion(uid))
            {
                continue;
            }

            var distSq = (_transform.GetWorldPosition(xform) - sourceWorldPos).LengthSquared();
            if (distSq < nearestDistSq)
            {
                nearestDistSq = distSq;
                nearest = uid;
            }
        }

        return nearest;
    }

    private void UpdateAllPinpointers()
    {
        var rule = _ruleSystem.GetRule();
        var pinpointerQuery = EntityQueryEnumerator<ClockworkPinpointerComponent, PinpointerComponent>();
        while (pinpointerQuery.MoveNext(out var uid, out var clockPin, out var pinpointer))
        {
            if (!pinpointer.IsActive)
                continue;

            if (rule?.Stage is not (ClockworkCultStage.NeedHeart or ClockworkCultStage.BreakSeals))
            {
                ClearPinpointer((uid, clockPin), pinpointer);
                continue;
            }

            if (rule.Stage == ClockworkCultStage.NeedHeart)
            {
                _ruleSystem.RefreshRitualZones(rule);
                if (clockPin.RitualTarget != null && clockPin.RitualZoneIndex >= 0 &&
                    clockPin.RitualZoneIndex < rule.RitualZones.Count)
                {
                    var zone = rule.RitualZones[clockPin.RitualZoneIndex];
                    if (_ruleSystem.IsRitualZoneAvailable(zone.Coords, rule) &&
                        _transform.ToMapCoordinates(zone.Coords).MapId == Transform(uid).MapID)
                    {
                        clockPin.RitualTarget = zone.Coords;
                        _pinpointer.SetTargetName((uid, pinpointer), zone.Name);
                        continue;
                    }
                }
                ClearPinpointer((uid, clockPin), pinpointer);
                continue;
            }

            if (clockPin.RitualTarget != null)
            {
                clockPin.RitualTarget = null;
                clockPin.RitualZoneIndex = -1;
                _pinpointer.SetTargetName((uid, pinpointer), null);
            }

            var target = FindPartByType(uid, clockPin.TargetMode);
            if (target == null)
            {
                foreach (var mode in PinpointerModes)
                {
                    target = FindPartByType(uid, mode);
                    if (target != null)
                    {
                        clockPin.TargetMode = mode;
                        break;
                    }
                }
            }

            if (target == null)
            {
                clockPin.ModeInitialized = false;
                _pinpointer.SetActive((uid, pinpointer), false);
            }

            _pinpointer.SetTarget((uid, pinpointer), target);
            SyncPinpointerAppearance(uid, pinpointer);
        }
    }

    private void SyncPinpointerAppearance(EntityUid uid, PinpointerComponent pinpointer)
    {
        _appearance.SetData(uid, PinpointerVisuals.IsActive, pinpointer.IsActive);
        _appearance.SetData(uid, PinpointerVisuals.TargetDistance, pinpointer.DistanceToTarget);
    }

    private static LocId GetPinpointerModeLocKey(ClockworkPartType mode)
    {
        return mode switch
        {
            ClockworkPartType.Dial => "clockwork-pinpointer-mode-dial",
            ClockworkPartType.Upper => "clockwork-pinpointer-mode-upper",
            ClockworkPartType.Lower => "clockwork-pinpointer-mode-lower",
            _ => "clockwork-pinpointer-mode-dial",
        };
    }
}
