using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Destructible;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

public sealed partial class HeartOfRatvarSystem
{
    private void InitializeAltar()
    {
        SubscribeLocalEvent<ClockworkAltarComponent, InteractUsingEvent>(OnAltarInteractUsing);
        SubscribeLocalEvent<ClockworkAltarComponent, ComponentShutdown>(OnAltarShutdown);
        SubscribeLocalEvent<ClockworkAltarComponent, DestructionEventArgs>(OnAltarDestruction);
    }

    private void OnAltarInteractUsing(Entity<ClockworkAltarComponent> altar, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!_shardQuery.HasComponent(args.Used) || _activeEnchantQuery.HasComponent(args.Used))
            return;

        if (!_cultistQuery.HasComponent(args.User))
            return;

        args.Handled = TryRequestSummonHeartOnAltar(altar, args.Used, args.User);
    }

    /// <summary>
    /// Проверяет, открыто ли на Алтаре окно подтверждения призыва Сердца.
    /// </summary>
    public bool HasOpenConfirmDialog(EntityUid altarUid) => _activeAltarConfirmDialogs.ContainsKey(altarUid);

    /// <summary>
    /// Возвращает активный EUI-диалог подтверждения призыва Сердца для Алтаря, если он открыт.
    /// </summary>
    public ConfirmSummonHeartEui? GetOpenConfirmDialog(EntityUid altarUid) => _activeAltarConfirmDialogs.GetValueOrDefault(altarUid);

    /// <summary>
    /// Принудительно закрывает открытое окно подтверждения призыва Сердца на Алтаре.
    /// </summary>
    public void ForceCloseAltarConfirmDialog(EntityUid altarUid)
    {
        if (_activeAltarConfirmDialogs.Remove(altarUid, out var eui))
            eui.ForceClose();
    }

    private void OnAltarShutdown(Entity<ClockworkAltarComponent> ent, ref ComponentShutdown args)
    {
        ForceCloseAltarConfirmDialog(ent.Owner);
    }

    private void OnAltarDestruction(Entity<ClockworkAltarComponent> ent, ref DestructionEventArgs args)
    {
        ForceCloseAltarConfirmDialog(ent.Owner);
    }

    private void ValidateOpenAltarConfirmDialogs()
    {
        _staleAltarDialogsBuffer.Clear();
        foreach (var (altarUid, eui) in _activeAltarConfirmDialogs)
        {
            if (!TryComp<ClockworkAltarComponent>(altarUid, out var altar) ||
                eui.Player?.AttachedEntity != eui.UserUid ||
                !CanSummonHeartOnAltar((altarUid, altar), eui.ShardUid, eui.UserUid, quiet: true))
            {
                _staleAltarDialogsBuffer.Add(altarUid);
            }
        }

        foreach (var altarUid in _staleAltarDialogsBuffer)
        {
            ForceCloseAltarConfirmDialog(altarUid);
        }
    }

    /// <summary>
    /// Открывает окно подтверждения призыва Сердца Ратвара при применении Странного осколка на Алтарь.
    /// </summary>
    public bool TryRequestSummonHeartOnAltar(Entity<ClockworkAltarComponent> altar, EntityUid shard, EntityUid user)
    {
        if (!CanSummonHeartOnAltar(altar, shard, user))
            return false;

        if (_activeAltarConfirmDialogs.TryGetValue(altar.Owner, out var existing))
        {
            if (existing.Player?.AttachedEntity == existing.UserUid &&
                CanSummonHeartOnAltar(altar, existing.ShardUid, existing.UserUid, quiet: true))
            {
                return false;
            }

            ForceCloseAltarConfirmDialog(altar.Owner);
        }

        if (!TryComp<ActorComponent>(user, out var actor))
            return false;

        var eui = new ConfirmSummonHeartEui(altar.Owner, shard, user, this);
        _activeAltarConfirmDialogs[altar.Owner] = eui;
        _euiManager.OpenEui(eui, actor.PlayerSession);
        return true;
    }

    /// <summary>
    /// Проверяет возможность призыва Сердца Ратвара на Алтаре Верующих.
    /// </summary>
    public bool CanSummonHeartOnAltar(Entity<ClockworkAltarComponent> altar, EntityUid shard, EntityUid user, bool quiet = false)
    {
        if (!altar.Owner.IsValid() || TerminatingOrDeleted(altar.Owner) || EntityManager.IsQueuedForDeletion(altar.Owner))
            return false;

        if (!user.IsValid() || TerminatingOrDeleted(user) || EntityManager.IsQueuedForDeletion(user))
            return false;

        if (!_cultistQuery.HasComponent(user))
            return false;

        if (!_mobState.IsAlive(user) || !_actionBlocker.CanInteract(user, altar.Owner))
            return false;

        if (TerminatingOrDeleted(shard) || EntityManager.IsQueuedForDeletion(shard))
            return false;

        if (!_shardQuery.HasComponent(shard) || _activeEnchantQuery.HasComponent(shard))
            return false;

        if (!_hands.IsHolding(user, shard))
            return false;

        var rule = _ruleSystem.GetRule();
        if (rule == null || rule.Stage != ClockworkCultStage.NeedHeart)
            return false;

        if (HasActiveHeart(rule) || HasActiveArk(rule))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-altar-heart-already-exists"), altar.Owner, user, PopupType.MediumCaution);
            return false;
        }

        if (!_xformQuery.TryGetComponent(altar.Owner, out var altarXform))
            return false;

        if (!_xformQuery.TryGetComponent(user, out var userXform) ||
            !_transform.InRange(altarXform.Coordinates, userXform.Coordinates, altar.Comp!.SummonInteractionRange))
        {
            return false;
        }

        if (!altarXform.Anchored)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-altar-not-anchored"), altar.Owner, user, PopupType.MediumCaution);
            return false;
        }

        if (_disguise.IsDisguised(altar.Owner))
            return false;

        if (!_xformQuery.TryGetComponent(shard, out var shardXform) ||
            !_transform.InRange(altarXform.Coordinates, shardXform.Coordinates, altar.Comp!.SummonInteractionRange))
        {
            return false;
        }

        var inZone = rule.RitualZones.Count == 0 ||
                     rule.RitualZones.Any(z => _ruleSystem.IsRitualZoneAvailable(z.Coords, rule) &&
                         _ruleSystem.IsInRitualZone(z.Coords, altarXform.Coordinates, rule));

        if (!inZone)
        {
            if (!quiet)
            {
                var zones = string.Join(", ", rule.RitualZones.Select(z => z.Name));
                _popup.PopupEntity(Loc.GetString("clockwork-altar-not-in-zone", ("zones", zones)), altar.Owner, user, PopupType.MediumCaution);
            }
            return false;
        }

        if (!IsAltarAreaClear3x3(altar.Owner, altarXform))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-altar-area-blocked"), altar.Owner, user, PopupType.MediumCaution);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Проверяет, что квадрат 3×3 вокруг Алтаря целиком лежит на гриде и не содержит плотных закреплённых препятствий.
    /// </summary>
    private bool IsAltarAreaClear3x3(EntityUid altarUid, TransformComponent altarXform)
    {
        if (altarXform.GridUid is not { } gridUid || !_gridQuery.TryGetComponent(gridUid, out var grid))
            return false;

        var centerTile = _maps.CoordinatesToTile(gridUid, grid, altarXform.Coordinates);

        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                var indices = centerTile + new Vector2i(dx, dy);
                if (_ruleSystem.IsEmptyOrSpaceTile(gridUid, grid, altarXform.MapUid, indices))
                    return false;

                var anchored = _maps.GetAnchoredEntities(gridUid, grid, indices);
                while (anchored.MoveNext(out var ent))
                {
                    if (ent == altarUid)
                        continue;

                    if (_physicsQuery.TryGetComponent(ent, out var phys) && phys.Hard && phys.CanCollide)
                        return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Завершает призыв Сердца после подтверждения в диалоге: повторно проверяет условия и поглощает осколок.
    /// </summary>
    public bool TryCompleteSummonHeartWithShard(EntityUid altarUid, EntityUid shardUid, EntityUid user, ConfirmSummonHeartEui? eui = null)
    {
        if (eui == null || (_activeAltarConfirmDialogs.TryGetValue(altarUid, out var active) && ReferenceEquals(active, eui)))
            _activeAltarConfirmDialogs.Remove(altarUid);

        if (!TryComp<ClockworkAltarComponent>(altarUid, out var altar))
            return false;

        if (_ruleSystem.GetRule() is { } rule)
            _ruleSystem.RefreshRitualZones(rule);

        if (!CanSummonHeartOnAltar((altarUid, altar), shardUid, user))
            return false;

        DoSummonHeart((altarUid, altar), shardUid);
        return true;
    }

    /// <summary>
    /// Снимает блокировку диалога при отмене призыва Сердца.
    /// </summary>
    public void OnSummonHeartCancelled(EntityUid altarUid, EntityUid user, ConfirmSummonHeartEui? eui = null, bool showPopup = true)
    {
        if (eui == null || (_activeAltarConfirmDialogs.TryGetValue(altarUid, out var active) && ReferenceEquals(active, eui)))
            _activeAltarConfirmDialogs.Remove(altarUid);

        if (showPopup && !Deleted(altarUid) && !Deleted(user))
            _popup.PopupEntity(Loc.GetString("clockwork-altar-confirm-cancelled"), altarUid, user);
    }

    private void DoSummonHeart(Entity<ClockworkAltarComponent> altar, EntityUid shardUid)
    {
        var rule = _ruleSystem.GetRule();
        if (rule == null || rule.Stage != ClockworkCultStage.NeedHeart || HasActiveHeart(rule) || HasActiveArk(rule))
            return;

        QueueDel(shardUid);
        ForceCloseAltarConfirmDialog(altar.Owner);

        var coords = Transform(altar.Owner).Coordinates;
        var heartProto = altar.Comp.HeartPrototype;
        var pinpointerProto = altar.Comp.PinpointerPrototype;
        var pinpointerCount = Math.Max(0, altar.Comp.PinpointerSpawnCount);

        Spawn(altar.Comp.ReconstructEffectPrototype, coords);
        if (altar.Comp.SummonHeartSound != null)
            _audio.PlayPvs(altar.Comp.SummonHeartSound, coords);

        PushEntitiesOutOfHeartZone(coords, altar.Owner, shardUid, altar.Comp);

        QueueDel(altar.Owner);

        var heartUid = Spawn(heartProto, coords);
        rule.ActiveHeart = heartUid;
        rule.RemainingSeals = PinpointerModes.Length;
        rule.Stage = ClockworkCultStage.BreakSeals;

        if (_heartQuery.TryGetComponent(heartUid, out var heartComp))
            SpawnCelestialParts(coords, heartComp);

        for (var i = 0; i < pinpointerCount; i++)
        {
            var angle = MathF.Tau * i / Math.Max(1, pinpointerCount);
            var offset = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            Spawn(pinpointerProto, coords.Offset(offset));
        }

        var location = GetLocationOrUnknown(coords);

        _chat.DispatchGlobalAnnouncement(
            Loc.GetString("clockwork-altar-summon-heart-announcement", ("location", location)),
            sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
            playDefault: true,
            colorOverride: Color.Gold);

        _ruleSystem.NotifyCultists(Loc.GetString("clockwork-heart-summoned-cult-notice"));
    }

    /// <summary>
    /// Выталкивает неприкреплённые сущности из 3×3 зоны коллайдера Сердца при его появлении,
    /// чтобы никто не застрял в <see cref="BodyType.Static"/>, а живые не-культисты были сбиты с ног.
    /// </summary>
    private void PushEntitiesOutOfHeartZone(EntityCoordinates heartCoords, EntityUid altarUid, EntityUid shardUid, ClockworkAltarComponent settings)
    {
        if (!_xformQuery.TryGetComponent(altarUid, out var altarXform))
            return;

        var altarParent = altarXform.ParentUid;
        var parentWorldRotation = _transform.GetWorldRotation(altarParent);
        var gridUid = altarXform.GridUid;
        MapGridComponent? grid = null;
        if (gridUid != null)
            _gridQuery.TryGetComponent(gridUid.Value, out grid);

        _lookupBuffer.Clear();
        _lookup.GetEntitiesInRange(heartCoords, settings.HeartClearanceSearchRange, _lookupBuffer, LookupFlags.Dynamic | LookupFlags.Sundries);

        foreach (var ent in _lookupBuffer)
        {
            if (ent == altarUid || ent == shardUid || TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
                continue;

            if (!_xformQuery.TryGetComponent(ent, out var entXform) || entXform.Anchored || entXform.ParentUid != altarParent)
                continue;

            if (!_physicsQuery.TryGetComponent(ent, out var entPhys) || entPhys.BodyType == BodyType.Static)
                continue;

            // Область и смещения считаем в общей локальной системе координат Алтаря и сущности.
            var delta = entXform.Coordinates.Position - heartCoords.Position;
            if (MathF.Abs(delta.X) >= settings.HeartClearanceHalfExtent || MathF.Abs(delta.Y) >= settings.HeartClearanceHalfExtent)
                continue;

            var baseDir = delta.LengthSquared() > 0.001f
                ? Vector2.Normalize(delta)
                : new Vector2(0f, -1f);

            var chosenDir = baseDir;
            var chosenOffset = ScaleToOutsideHeartBox(baseDir, settings.HeartClearanceTargetExtent);

            if (gridUid != null && grid != null)
            {
                for (var step = 0; step < 8; step++)
                {
                    var angleOffset = step switch
                    {
                        0 => 0f,
                        1 => MathF.PI / 4f,
                        2 => -MathF.PI / 4f,
                        3 => MathF.PI / 2f,
                        4 => -MathF.PI / 2f,
                        5 => 3f * MathF.PI / 4f,
                        6 => -3f * MathF.PI / 4f,
                        _ => MathF.PI,
                    };

                    var candidateDir = new Angle(angleOffset).RotateVec(baseDir);
                    var candidateOffset = ScaleToOutsideHeartBox(candidateDir, settings.HeartClearanceTargetExtent);
                    var candidateTile = _maps.CoordinatesToTile(gridUid.Value, grid, heartCoords.Offset(candidateOffset));
                    var tileRef = _maps.GetTileRef(gridUid.Value, grid, candidateTile);
                    if (tileRef.Tile.IsEmpty)
                        continue;

                    var blocked = false;
                    var anchored = _maps.GetAnchoredEntities(gridUid.Value, grid, candidateTile);
                    while (anchored.MoveNext(out var anchoredUid))
                    {
                        if (_physicsQuery.TryGetComponent(anchoredUid, out var anchoredPhys) &&
                            anchoredPhys.Hard &&
                            anchoredPhys.CanCollide)
                        {
                            blocked = true;
                            break;
                        }
                    }

                    if (!blocked)
                    {
                        chosenDir = candidateDir;
                        chosenOffset = candidateOffset;
                        break;
                    }
                }
            }

            _transform.SetCoordinates(ent, heartCoords.Offset(chosenOffset));
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: entPhys);

            if (_mobStateQuery.TryGetComponent(ent, out var mobState) &&
                _mobState.IsAlive(ent, mobState) &&
                !_cultistQuery.HasComponent(ent))
            {
                var worldDirection = parentWorldRotation.RotateVec(chosenDir);
                _throwing.TryThrow(ent, worldDirection * settings.HeartClearanceThrowDistance, baseThrowSpeed: settings.HeartClearanceThrowSpeed, playSound: false, doSpin: false);
                _stun.TryKnockdown(ent, settings.HeartClearanceKnockdownDuration, force: true);
                _popup.PopupEntity(Loc.GetString("clockwork-heart-push-back"), ent, ent, PopupType.LargeCaution);
            }
        }
    }

    private static Vector2 ScaleToOutsideHeartBox(Vector2 dir, float extent)
    {
        var maxAxis = MathF.Max(MathF.Abs(dir.X), MathF.Abs(dir.Y));
        return maxAxis > 0.001f
            ? dir * (extent / maxAxis)
            : new Vector2(0f, -extent);
    }

    private bool HasActiveHeart(ClockworkCultRuleComponent rule)
    {
        if (rule.ActiveHeart is { } activeHeart &&
            !TerminatingOrDeleted(activeHeart) &&
            !EntityManager.IsQueuedForDeletion(activeHeart) &&
            _heartQuery.HasComponent(activeHeart))
        {
            return true;
        }

        var query = EntityQueryEnumerator<HeartOfRatvarComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid))
                return true;
        }

        return false;
    }

    private bool HasActiveArk(ClockworkCultRuleComponent rule)
    {
        if (rule.ActiveArk is { } activeArk &&
            !TerminatingOrDeleted(activeArk) &&
            !EntityManager.IsQueuedForDeletion(activeArk) &&
            _arkQuery.HasComponent(activeArk))
        {
            return true;
        }

        var query = EntityQueryEnumerator<ArkOfClockworkJusticarComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid))
                return true;
        }

        return false;
    }
}
