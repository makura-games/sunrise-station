using System.Linq;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Humanoid;
using Content.Shared.Destructible;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Map;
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
        if (!_shardQuery.HasComp(shard) || !_cultistQuery.HasComp(user))
            return false;

        if (_ruleSystem.GetRule() is { } rule)
            _ruleSystem.RefreshRitualZones(rule);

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

        if (!HasComp<HumanoidProfileComponent>(user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-altar-humanoid-required"), altar.Owner, user, PopupType.MediumCaution);
            return false;
        }

        if (!_mobState.IsAlive(user) || !_actionBlocker.CanInteract(user, altar.Owner))
            return false;

        if (TerminatingOrDeleted(shard) || EntityManager.IsQueuedForDeletion(shard) || !_shardQuery.HasComponent(shard))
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

        if (altarXform.GridUid is not { } gridUid || !_ruleSystem.IsRitualGrid(gridUid) ||
            !_gridQuery.TryComp(gridUid, out var grid))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-altar-off-station"), altar.Owner, user, PopupType.MediumCaution);
            return false;
        }

        var center = _maps.CoordinatesToTile(gridUid, grid, altarXform.Coordinates);
        if (_ruleSystem.GetRitualSiteError(gridUid, grid, center) is { } error)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString(error), altar.Owner, user, PopupType.MediumCaution);
            return false;
        }

        List<string>? availableNames = quiet ? null : new List<string>();
        foreach (var zone in rule.RitualZones)
        {
            if (!_ruleSystem.IsRitualZoneAvailable(zone.Coords, rule))
                continue;

            if (zone.Coords.EntityId == gridUid && _ruleSystem.IsInRitualZone(zone.Coords, altarXform.Coordinates, rule))
                return true;

            availableNames?.Add(zone.Name);
        }

        if (!quiet)
        {
            var reason = availableNames!.Count == 0
                ? Loc.GetString("clockwork-pinpointer-no-ritual-zones")
                : Loc.GetString("clockwork-altar-not-in-zone", ("zones", string.Join(", ", availableNames)));
            _popup.PopupEntity(reason, altar.Owner, user, PopupType.MediumCaution);
        }
        return false;
    }

    /// <summary>
    /// Завершает призыв Сердца после подтверждения в диалоге: повторно проверяет условия и поглощает осколок.
    /// </summary>
    public bool TryCompleteSummonHeartWithShard(EntityUid altarUid, EntityUid shardUid, EntityUid user, ConfirmSummonHeartEui? eui = null)
    {
        if (eui != null && (!_activeAltarConfirmDialogs.TryGetValue(altarUid, out var active) ||
            !ReferenceEquals(active, eui) || eui.UserUid != user || eui.ShardUid != shardUid))
            return false;
        _activeAltarConfirmDialogs.Remove(altarUid);

        if (!TryComp<ClockworkAltarComponent>(altarUid, out var altar))
            return false;

        if (_ruleSystem.GetRule() is { } rule)
            _ruleSystem.RefreshRitualZones(rule);

        if (!CanSummonHeartOnAltar((altarUid, altar), shardUid, user))
            return false;

        DoSummonHeart((altarUid, altar), shardUid, user);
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

    private void DoSummonHeart(Entity<ClockworkAltarComponent> altar, EntityUid shardUid, EntityUid user)
    {
        var rule = _ruleSystem.GetRule();
        if (rule == null || rule.Stage != ClockworkCultStage.NeedHeart || HasActiveHeart(rule) || HasActiveArk(rule))
            return;

        QueueDel(shardUid);
        ForceCloseAltarConfirmDialog(altar.Owner);

        var coords = Transform(altar.Owner).Coordinates;
        var heartProto = altar.Comp.HeartPrototype;
        var pinpointerProto = altar.Comp.PinpointerPrototype;

        Spawn(altar.Comp.ReconstructEffectPrototype, coords);
        if (altar.Comp.SummonHeartSound != null)
            _audio.PlayPvs(altar.Comp.SummonHeartSound, coords);

        PushEntitiesOutOfHeartZone(coords, altar.Owner, shardUid, altar.Comp);

        QueueDel(altar.Owner);

        var heartUid = Spawn(heartProto, coords);
        rule.ActiveHeart = heartUid;
        rule.RemainingSeals = ClockworkParts.Types.Count;
        rule.Stage = ClockworkCultStage.BreakSeals;

        if (_heartQuery.TryGetComponent(heartUid, out var heartComp))
            SpawnCelestialParts(coords, heartComp);

        var pointer = Spawn(pinpointerProto, Transform(user).Coordinates);
        _hands.TryPickupAnyHand(user, pointer);

        var location = GetLocationOrUnknown(coords);

        _chat.DispatchGlobalAnnouncement(
            Loc.GetString("clockwork-altar-summon-heart-announcement", ("location", location)),
            sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
            playDefault: true,
            colorOverride: Color.Gold);

        _ruleSystem.NotifyCultists(Loc.GetString("clockwork-heart-summoned-cult-notice"));
    }

    private void PushEntitiesOutOfHeartZone(EntityCoordinates origin, EntityUid altar, EntityUid shard,
        ClockworkAltarComponent settings)
    {
        _placement.ClearArea(origin, settings.HeartClearanceSearchRange, settings.HeartClearanceHalfExtent,
            ClockworkCultRuleSystem.HeartExitOffsets,
            uid => uid == altar || uid == shard || HasComp<ClockworkStoppedRitualComponent>(uid),
            (ent, direction) =>
            {
                if (!_mobStateQuery.TryComp(ent, out var state) || !_mobState.IsAlive(ent, state) || _cultistQuery.HasComp(ent))
                    return;

                _throwing.TryThrow(ent, direction * settings.HeartClearanceThrowDistance,
                    baseThrowSpeed: settings.HeartClearanceThrowSpeed, playSound: false, doSpin: false);
                _stun.TryKnockdown(ent, settings.HeartClearanceKnockdownDuration, force: true);
                _popup.PopupEntity(Loc.GetString("clockwork-heart-push-back"), ent, ent, PopupType.LargeCaution);
            });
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
