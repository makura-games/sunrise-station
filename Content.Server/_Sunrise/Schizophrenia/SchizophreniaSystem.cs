using Content.Server.Chat.Systems;
using Content.Server.Damage.Systems;
using Content.Server.NPC.Components;
using Content.Server.Popups;
using Content.Server.Storage.EntitySystems;
using Content.Server.Traits;
using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Alert;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Medical;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Robust.Server.GameStates;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Schizophrenia;

/// <summary>
/// Серверная система обработки приступов шизофрении и нанесения урона мозгу.
/// </summary>
public sealed partial class SchizophreniaSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private VomitSystem _vomit = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private SleepingSystem _sleeping = default!;
    [Dependency] private PvsOverrideSystem _pvs = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private NamingSystem _naming = default!;
    [Dependency] private MovementSpeedModifierSystem _moveSpeed = default!;
    [Dependency] private StorageSystem _storage = default!;
    [Dependency] private EntityQuery<NPCSteeringComponent> _steeringQuery = default!;
    [Dependency] private EntityQuery<MovementSpeedModifierComponent> _moveSpeedQuery = default!;

    // System state: временное хранение состояния похищения для целей без SchizophreniaComponent
    private readonly Dictionary<EntityUid, SchizophreniaComponent> _tempAbductions = new();
    // System state: активные серверные PVS-оверрайды и подмены голоса для галлюцинации SameFace
    private readonly Dictionary<EntityUid, (TimeSpan EndTime, ProtoId<TTSVoicePrototype>? VoiceId, EntityUid? Template, ICommonSession Session)> _activeSameFace = new();
    private readonly List<EntityUid> _finishedAbductions = new();
    private readonly List<EntityUid> _expiredSameFace = new();
    private static readonly ProtoId<EmotePrototype>[] DefaultBrainTickle4Emotes = ["Scream", "Crying"];
    private static readonly ProtoId<TagPrototype> PrescriptionTag = "SchizophreniaPrescription";
    private enum HallucinationTier : byte
    {
        Light,
        Medium,
        Heavy
    }

    private static readonly HallucinationType[] LightHallucinations =
    [
        HallucinationType.FakeSpeech,
        HallucinationType.VoiceInHead,
        HallucinationType.RusherPhantom,
        HallucinationType.PhantomAirlockSteps,
        HallucinationType.TeslaApproach,
        HallucinationType.SpaceTeleport
    ];

    private static readonly HallucinationType[] MediumHallucinations =
    [
        HallucinationType.CritterAttack,
        HallucinationType.EnemyAppear,
        HallucinationType.EyeInterface,
        HallucinationType.SpeechReplace,
        HallucinationType.BrainTickle,
        HallucinationType.SameFace
    ];

    private static readonly HallucinationType[] HeavyHallucinations =
    [
        HallucinationType.BloodyCorpses,
        HallucinationType.FakeSuicide,
        HallucinationType.ShadowStalker
    ];

    private static readonly HashSet<HallucinationType> OneTimePerRoundEvents =
    [
        HallucinationType.SpaceTeleport,
        HallucinationType.BloodyCorpses,
        HallucinationType.FakeSuicide,
        HallucinationType.ShadowStalker
    ];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<EyeComponent, GetVisMaskEvent>(OnGetVisMask);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete, after: [typeof(TraitSystem)]);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var stalkerQuery = EntityQueryEnumerator<HallucinationEntityComponent>();
        while (stalkerQuery.MoveNext(out var stalkerUid, out var hallu))
        {
            if (!hallu.IsShadowStalker || TerminatingOrDeleted(stalkerUid))
                continue;

            if (!Exists(hallu.Viewer))
            {
                CleanupHallucination(stalkerUid);
                continue;
            }

            // Обновляем цель навигации только при смещении игрока > 0.8 тайла, чтобы не сбрасывать маршрут каждый тик
            if (_steeringQuery.TryComp(stalkerUid, out var steering))
            {
                var newCoords = Transform(hallu.Viewer).Coordinates;
                if (!steering.Coordinates.IsValid(EntityManager) ||
                    steering.Coordinates.EntityId != newCoords.EntityId ||
                    (steering.Coordinates.Position - newCoords.Position).LengthSquared() > 0.64f)
                {
                    steering.Coordinates = newCoords;
                }

                // Если патфайндинг упёрся в мебель/шлюз и встал (NoPath) — двигаем силуэт напрямую к игроку
                if (steering.Status == SteeringStatus.NoPath)
                {
                    var stalkerSpeed = _moveSpeedQuery.TryComp(stalkerUid, out var stalkerMove)
                        ? stalkerMove.CurrentSprintSpeed
                        : 4.0f;
                    _sharedSchizo.TryMovePhantomToViewer(stalkerUid, hallu, stalkerSpeed, 0.3f, frameTime);
                }
            }

            var viewerComp = CompOrNull<SchizophreniaComponent>(hallu.Viewer) ?? new SchizophreniaComponent();
            var viewerCfg = _proto.Index(viewerComp.Config);
            var viewerPos = _transform.GetMapCoordinates(hallu.Viewer);
            var stalkerPos = _transform.GetMapCoordinates(stalkerUid);

            if (viewerPos.MapId == stalkerPos.MapId &&
                (viewerPos.Position - stalkerPos.Position).Length() <= viewerCfg.ShadowStalkerCatchDistance)
            {
                HandleShadowStalkerCatch(stalkerUid, hallu.Viewer, viewerComp);
            }
        }

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<SchizophreniaComponent, ActorComponent>();
        while (query.MoveNext(out var uid, out var comp, out var actor))
        {
            if (comp.NeedsFlavorReroll)
            {
                comp.NeedsFlavorReroll = false;
                RollNextHallucinationFlavor((uid, comp));
            }
            UpdateSeverityAndTreatment((uid, comp), now, frameTime);
            ProcessTierTimers((uid, comp), actor.PlayerSession, now);
            UpdateCultistAbduction((uid, comp), now);
        }
        UpdateBrainTickle4Emotes(now);

        if (_tempAbductions.Count > 0)
        {
            _finishedAbductions.Clear();
            foreach (var (targetUid, tempComp) in _tempAbductions)
            {
                if (!Exists(targetUid))
                {
                    _finishedAbductions.Add(targetUid);
                    continue;
                }

                if (tempComp.CultistAbductionEndTime != TimeSpan.Zero && now >= tempComp.CultistAbductionEndTime)
                {
                    EndCultistAbduction(targetUid, tempComp, screamOnWake: true);
                    _finishedAbductions.Add(targetUid);
                }
            }

            foreach (var uid in _finishedAbductions)
                _tempAbductions.Remove(uid);
        }
        if (_activeSameFace.Count > 0)
        {
            _expiredSameFace.Clear();
            foreach (var (uid, state) in _activeSameFace)
            {
                if (!Exists(uid) || now >= state.EndTime || state.Session.Status == SessionStatus.Disconnected)
                    _expiredSameFace.Add(uid);
            }

            if (_expiredSameFace.Count > 0)
            {
                foreach (var uid in _expiredSameFace)
                    ClearSameFaceOverride(uid);
            }
        }
        var muteHumansQuery = EntityQueryEnumerator<MuteHumansComponent>();
        while (muteHumansQuery.MoveNext(out var muteUid, out var muteHumans))
        {
            if (now >= muteHumans.EndTime)
                RemComp<MuteHumansComponent>(muteUid);
        }

        var pendingStalkerQuery = EntityQueryEnumerator<PendingShadowStalkerComponent>();
        while (pendingStalkerQuery.MoveNext(out var stalkerTargetUid, out var pendingStalker))
        {
            if (now < pendingStalker.SpawnTime)
                continue;

            var stalkerComp = new SchizophreniaComponent { Config = pendingStalker.Config };
            var chaseDuration = pendingStalker.ChaseDuration;
            RemComp<PendingShadowStalkerComponent>(stalkerTargetUid);

            var stalkerCfg = _proto.Index(stalkerComp.Config);
            if (!_status.HasStatusEffect(stalkerTargetUid, stalkerCfg.SuppressionStatusEffect))
                SpawnShadowStalker(stalkerTargetUid, stalkerComp, chaseDuration);
        }

        var pendingDownQuery = EntityQueryEnumerator<PendingShadowStalkerDownComponent>();
        while (pendingDownQuery.MoveNext(out var downTargetUid, out var pendingDown))
        {
            if (now < pendingDown.DownTime)
                continue;

            var downCfg = _proto.Index(pendingDown.Config);
            RemComp<PendingShadowStalkerDownComponent>(downTargetUid);

            _stamina.TakeStaminaDamage(downTargetUid, downCfg.ShadowStalkerStaminaDamage, visual: false);
            _chat.TryEmoteWithChat(downTargetUid, downCfg.ShadowStalkerScreamEmote, ignoreActionBlocker: true);
        }
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<SchizophreniaComponent> ent, ref ComponentStartup args)
    {
        var now = _timing.CurTime;
        var cfg = _proto.Index(ent.Comp.Config);
        ent.Comp.SeverityStage = 0;
        ent.Comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(cfg.InitialGracePeriod);
        ent.Comp.NextMediumEpisodeTime = now + TimeSpan.FromSeconds(cfg.MediumEpisodeInterval);
        ent.Comp.NextHeavyEpisodeTime = now + TimeSpan.FromSeconds(cfg.HeavyEpisodeInterval);

        ScheduleNextStageIncrease(ent.Comp, now);
        RollNextHallucinationFlavor(ent);
        UpdateSeverityAlert(ent.Owner, ent.Comp);
        ResetToStageZero(ent, _timing.CurTime);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<SchizophreniaComponent> ent, ref ComponentShutdown args)
    {
        var cfg = _proto.Index(ent.Comp.Config);
        _alerts.ClearAlert(ent.Owner, cfg.SeverityAlert);
        EndCultistAbduction(ent.Owner, ent.Comp, screamOnWake: false);
        CleanupAllHallucinationsForViewer(ent.Owner);
        ClearSameFaceOverride(ent.Owner);

        if (TryComp<ActorComponent>(ent.Owner, out var actor))
            RaiseNetworkEvent(new SchizophreniaClearEffectsEvent(), actor.PlayerSession);
    }
    [SubscribeLocalEvent]
    private void OnHallucinationShutdown(Entity<HallucinationEntityComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Viewer != EntityUid.Invalid && Exists(ent.Comp.Viewer))
            ReleaseViewerVisibilityIfEmpty(ent.Comp.Viewer, ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnSuppressionEffectApplied(Entity<StatusEffectComponent> ent, ref StatusEffectAppliedEvent args)
    {
        if (MetaData(ent.Owner).EntityPrototype?.ID != "SunriseStatusEffectSchizophreniaSuppression")
            return;

        if (!HasComp<SchizophreniaComponent>(args.Target))
            QueueDel(ent.Owner);
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        if (!HasComp<SchizophreniaComponent>(ev.Mob))
            return;

        var coords = Transform(ev.Mob).Coordinates;

        var canister = Spawn("PillCanisterSchizophreniaMannitol", coords);
        if (!_inventory.TryGetSlotEntity(ev.Mob, "back", out var back) ||
            !_storage.Insert(back.Value, canister, out _, playSound: false))
        {
            _hands.PickupOrDrop(ev.Mob, canister);
        }

        var paper = Spawn("PaperSchizophreniaPrescription", coords);
        if (TryComp<PaperComponent>(paper, out var paperComp))
        {
            var doctorName = _naming.GetName("Human");
            var variant = _random.Next(1, 4);
            var text = Loc.GetString($"schizophrenia-prescription-{variant}", ("doctor", doctorName));
            _paper.SetContent((paper, paperComp), text);
        }

        if (back == null || !_storage.Insert(back.Value, paper, out _, playSound: false))
            _hands.PickupOrDrop(ev.Mob, paper);
    }

    [SubscribeLocalEvent]
    private void OnSleepStateChanged(Entity<SchizophreniaComponent> ent, ref SleepStateChangedEvent args)
    {
        if (ent.Comp.IsSpawningCultistAbduction) return;

        if (!args.FellAsleep)
            return;

        var comp = ent.Comp;
        var now = _timing.CurTime;
        var cfg = _proto.Index(comp.Config);

        if (comp.SeverityStage < cfg.MaxSeverityStage)
            return;

        if (now < comp.NextCultistAbductionCheckTime || _status.HasStatusEffect(ent.Owner, cfg.SuppressionStatusEffect) || _sharedSchizo.HasActiveHallucination(ent.Owner, comp, now))
            return;

        if (!TryComp<ActorComponent>(ent.Owner, out var actor))
            return;

        comp.NextCultistAbductionCheckTime = now + TimeSpan.FromSeconds(cfg.CultistAbductionCooldown);

        if (!_random.Prob(cfg.CultistAbductionChance))
            return;

        TriggerHallucinationByType(ent.Owner, comp, actor.PlayerSession, HallucinationType.CultistAbduction);
    }
    private void EndCultistAbduction(EntityUid uid, SchizophreniaComponent comp, bool screamOnWake, bool wakeUp = true)
    {
        var cfg = _proto.Index(comp.Config);
        if (comp.CultistAbductionEndTime == TimeSpan.Zero && comp.SavedWakeThreshold == null)
            return;

        comp.CultistAbductionEndTime = TimeSpan.Zero;
        if (TryComp<SchizophreniaComponent>(uid, out var ownedComp) && ReferenceEquals(ownedComp, comp))
            Dirty(uid, comp);

        CleanupAllHallucinationsForViewer(uid);

        if (TryComp<SleepingComponent>(uid, out var sleeping) && comp.SavedWakeThreshold != null)
        {
            sleeping.WakeThreshold = comp.SavedWakeThreshold.Value;
            Dirty(uid, sleeping);
        }

        comp.SavedWakeThreshold = null;

        if (!wakeUp)
            return;

        _status.TryRemoveStatusEffect(uid, SleepingSystem.StatusEffectForcedSleeping);
        _sleeping.TryWaking(uid);
        RemCompDeferred<SleepingComponent>(uid);

        if (screamOnWake)
            _chat.TryEmoteWithChat(uid, cfg.CultistWakeEmote, ignoreActionBlocker: true);
    }

    [SubscribeLocalEvent]
    private void OnMobStateChanged(Entity<SchizophreniaComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        RemComp<SchizophreniaComponent>(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnTargetDefibrillated(Entity<SchizophreniaComponent> ent, ref TargetDefibrillatedEvent args)
    {
        var comp = ent.Comp;
        var cfg = _proto.Index(comp.Config);
        if (comp.SeverityStage < cfg.MaxSeverityStage)
            return;

        if (!TryComp<SleepingComponent>(ent.Owner, out var sleeping))
            return;

        sleeping.WakeThreshold = FixedPoint2.New(2);
        Dirty(ent.Owner, sleeping);

        comp.EctShocksApplied++;

        if (comp.EctShocksApplied < cfg.EctShocksRequired)
        {
            // Server-only: серверное уведомление о прогрессе электросудорожной терапии
            _popup.PopupEntity(
                Loc.GetString("schizophrenia-ect-progress",
                    ("target", Identity.Entity(ent.Owner, EntityManager)),
                    ("current", comp.EctShocksApplied),
                    ("required", cfg.EctShocksRequired)),
                ent.Owner,
                PopupType.Medium);
            return;
        }

        _popup.PopupEntity(
            Loc.GetString("schizophrenia-ect-complete", ("target", Identity.Entity(ent.Owner, EntityManager))),
            ent.Owner,
            PopupType.MediumCaution);

        ResetToStageZero(ent, _timing.CurTime);
    }

    [SubscribeLocalEvent]
    private void OnBeforeDefibrillatorZaps(Entity<SchizophreniaComponent> ent, ref TargetBeforeDefibrillatorZapsEvent args)
    {
        var comp = ent.Comp;
        var cfg = _proto.Index(comp.Config);
        // Временно повышаем порог пробуждения от урона, чтобы пациент не просыпался от разряда во время ЭСТ
        if (comp.SeverityStage == cfg.MaxSeverityStage && TryComp<SleepingComponent>(ent.Owner, out var sleeping))
        {
            sleeping.WakeThreshold = FixedPoint2.New(20);
            Dirty(ent.Owner, sleeping);
        }
    }

    [SubscribeLocalEvent]
    private void OnTargetIngested(Entity<SchizophreniaComponent> ent, ref IngestedEvent args)
    {
        RollNextHallucinationFlavor(ent);
    }

    /// <summary>
    /// Выбирает случайный галлюцинаторный вкус из списка <see cref="SchizophreniaComponent.HallucinationFlavors"/> с вероятностью <see cref="SchizophreniaComponent.FlavorHallucinationChance"/>.
    /// </summary>
    public void RollNextHallucinationFlavor(Entity<SchizophreniaComponent> ent)
    {
        var comp = ent.Comp;
        var cfg = _proto.Index(comp.Config);
        if (cfg.HallucinationFlavors.Count == 0 || !_random.Prob(cfg.FlavorHallucinationChance))
        {
            comp.NextHallucinationFlavor = null;
        }
        else
        {
            comp.NextHallucinationFlavor = _random.Pick(cfg.HallucinationFlavors);
        }

        Dirty(ent);
    }
    private void OnPlayerDetached(PlayerDetachedEvent args)
    {
        if (_tempAbductions.Remove(args.Entity, out var tempComp))
            EndCultistAbduction(args.Entity, tempComp, screamOnWake: false);
        if (TryComp<SchizophreniaComponent>(args.Entity, out var comp))
            EndCultistAbduction(args.Entity, comp, screamOnWake: false);

        ClearSameFaceOverride(args.Entity);

        CleanupAllHallucinationsForViewer(args.Entity);
        RaiseNetworkEvent(new SchizophreniaClearEffectsEvent(), args.Player);
    }

    /// <summary>
    /// Маршрутизирует запуск конкретной галлюцинации на сервере или клиенте и блокирует наложение новых ивентов на время её действия.
    /// </summary>
    public bool TriggerHallucinationByType(
        EntityUid target,
        SchizophreniaComponent comp,
        ICommonSession session,
        HallucinationType type,
        string? customText = null,
        bool recordRoundLimit = false)
    {
        var duration = 0f;
        var variant = 0;
        var cfg = _proto.Index(comp.Config);

        switch (type)
        {
            case HallucinationType.SpaceTeleport:
                duration = _random.NextFloat(cfg.MinSpaceDuration, cfg.MaxSpaceDuration);
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), duration), session);
                break;

            case HallucinationType.EnemyAppear:
                duration = cfg.MaxAttackerDuration;
                if (!TrySpawnServerAttacker(target, comp, isCritter: false))
                    return false;
                break;

            case HallucinationType.CritterAttack:
                duration = cfg.MaxAttackerDuration;
                if (!TrySpawnServerAttacker(target, comp, isCritter: true))
                    return false;
                break;

            case HallucinationType.FakeSuicide:
                duration = cfg.FakeSuicideWaitTimeout;
                if (!SpawnFakeSuicide(target, comp))
                    return false;
                break;

            case HallucinationType.EyeInterface:
                duration = _random.NextFloat(cfg.MinEyeUiDuration, cfg.MaxEyeUiDuration);
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), duration, customText), session);
                duration += cfg.EyeUiFadeOutDuration;
                break;

            case HallucinationType.RusherPhantom:
                duration = cfg.RusherMaxDuration;
                if (!SpawnRusherPhantom(target, comp))
                    return false;
                break;

            case HallucinationType.SpeechReplace:
                duration = cfg.SpeechReplaceDuration;
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), duration, customText), session);
                break;

            case HallucinationType.BrainTickle:
                variant = PickAvailableBrainTickleVariant(comp, recordRoundLimit);
                duration = variant switch
                {
                    1 => cfg.BrainTickle1Duration,
                    2 => cfg.BrainTickle2Duration,
                    3 => cfg.BrainTickle3Duration,
                    _ => cfg.BrainTickle4Duration
                };
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), duration, customText, variant), session);

                if (variant == 4)
                {
                    _vomit.Vomit(target);
                    _stun.TryUpdateParalyzeDuration(target, TimeSpan.FromSeconds(cfg.BrainTickle4StunDuration));
                    duration = Math.Max(duration, cfg.BrainTickle4StunDuration);

                    var now = _timing.CurTime;
                    var brainTickle = EnsureComp<BrainTickle4Component>(target);
                    brainTickle.Config = comp.Config;
                    brainTickle.EndTime = now + TimeSpan.FromSeconds(duration);
                    brainTickle.NextEmoteTime = now + TimeSpan.FromSeconds(cfg.BrainTickle4EmoteInterval);
                }
                break;

            case HallucinationType.BloodyCorpses:
                var corpsesDuration = _random.NextFloat(cfg.MinCorpsesDuration, cfg.MaxCorpsesDuration);
                if (!SpawnBloodyCorpses(target, comp, corpsesDuration))
                    return false;
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), corpsesDuration), session);
                var corpseMute = EnsureComp<MuteHumansComponent>(target);
                corpseMute.EndTime = _timing.CurTime + TimeSpan.FromSeconds(corpsesDuration);
                duration = corpsesDuration + cfg.CorpsesFadeOutDuration;
                break;


            case HallucinationType.PhantomAirlockSteps:
                duration = 0.45f + cfg.PhantomStepCount * cfg.PhantomStepInterval + 1.5f;
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), 0f, customText), session);
                break;

            case HallucinationType.TeslaApproach:
                duration = cfg.PhantomTeslaMaxDuration;
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), 0f, customText), session);
                break;
            case HallucinationType.CultistAbduction:
                duration = cfg.CultistAbductionDuration;
                if (!SpawnCultistAbduction(target, comp))
                    return false;
                break;

            case HallucinationType.SameFace:
                ClearSameFaceOverride(target);
                duration = _random.NextFloat(cfg.MinSameFaceDuration, cfg.MaxSameFaceDuration);

                if (comp.SeverityStage >= cfg.MaxSeverityStage &&
                    cfg.EnemyPrototypes.Count > 0 &&
                    _random.Prob(cfg.SameFaceMonsterChance))
                {
                    var monsterProto = _random.Pick(cfg.EnemyPrototypes);
                    _activeSameFace[target] = (_timing.CurTime + TimeSpan.FromSeconds(duration), null, null, session);

                    RaiseNetworkEvent(
                        new SchizophreniaHallucinationEvent(
                            type,
                            GetNetEntity(target),
                            duration,
                            customText,
                            templatePrototype: monsterProto),
                        session);
                    break;
                }

                var targetMap = Transform(target).MapID;
                if (targetMap == MapId.Nullspace)
                    return false;

                var candidates = new List<EntityUid>();
                var query = EntityQueryEnumerator<HumanoidProfileComponent, MobStateComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out _, out var mobState, out var xform))
                {
                    if (uid != target &&
                        xform.MapID == targetMap &&
                        !HasComp<HallucinationEntityComponent>(uid) &&
                        _mobState.IsAlive(uid, mobState))
                    {
                        candidates.Add(uid);
                    }
                }

                if (candidates.Count == 0)
                    return false;

                var template = _random.Pick(candidates);
                var voiceId = TryComp<TTSComponent>(template, out var templateTts)
                    ? templateTts.VoicePrototypeId
                    : null;

                _pvs.AddSessionOverride(template, session);
                _activeSameFace[target] = (_timing.CurTime + TimeSpan.FromSeconds(duration), voiceId, template, session);

                RaiseNetworkEvent(
                    new SchizophreniaHallucinationEvent(
                        type,
                        GetNetEntity(target),
                        duration,
                        customText,
                        templateEntity: GetNetEntity(template)),
                    session);
                break;

            case HallucinationType.ShadowStalker:
                if (!CanAssignPersonalLayer(target))
                    return false;

                var introTotal = cfg.ShadowStalkerInitialDuration + cfg.ShadowStalkerSilenceDelay;
                var chaseDur = cfg.ShadowStalkerChaseDuration;
                var spawnNow = _timing.CurTime;
                var pendingStalker = EnsureComp<PendingShadowStalkerComponent>(target);
                pendingStalker.Config = comp.Config;
                pendingStalker.SpawnTime = spawnNow + TimeSpan.FromSeconds(introTotal);
                pendingStalker.ChaseDuration = chaseDur;
                var stalkerMute = EnsureComp<MuteHumansComponent>(target);
                stalkerMute.EndTime = spawnNow + TimeSpan.FromSeconds(introTotal + chaseDur);

                RaiseNetworkEvent(
                    new SchizophreniaHallucinationEvent(type, GetNetEntity(target), introTotal + chaseDur),
                    session);
                duration = introTotal + chaseDur + cfg.ShadowStalkerFadeOutDuration;
                break;
            default:
                duration = 4f;
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), 0f, customText), session);
                break;
        }

        comp.ActiveHallucinationEndTime = _timing.CurTime + TimeSpan.FromSeconds(Math.Max(duration, 3f));

        if (recordRoundLimit && OneTimePerRoundEvents.Contains(type))
            comp.TriggeredOneTimeEvents.Add(type);

        return true;
    }

    private void ProcessTierTimers(Entity<SchizophreniaComponent> ent, ICommonSession session, TimeSpan now)
    {
        var comp = ent.Comp;
        var cfg = _proto.Index(comp.Config);
        if (comp.SeverityStage <= 0)
            return;

        // Пока действует лекарство — галлюцинации и социальные попапы заглушены
        if (_status.HasStatusEffect(ent.Owner, cfg.SuppressionStatusEffect))
            return;

        // Социальные попапы для окружающих на 4-й стадии
        if (comp.SeverityStage >= cfg.MaxSeverityStage &&
            comp.NextSocialSymptomTime != TimeSpan.Zero &&
            now >= comp.NextSocialSymptomTime)
        {
            ScheduleNextSocialSymptom(comp, now);

            if (_sharedSchizo.CanTriggerEpisode(ent) && !_sharedSchizo.HasActiveHallucination(ent.Owner, comp, now) && cfg.SocialSymptomPhraseCount > 0)
            {
                var idx = _random.Next(1, cfg.SocialSymptomPhraseCount + 1);
                _popup.PopupEntity(
                    Loc.GetString($"schizophrenia-social-popup-{idx}", ("target", Identity.Entity(ent.Owner, EntityManager))),
                    ent.Owner,
                    PopupType.SmallCaution);
            }
        }

        var heavyReady = comp.SeverityStage >= 2 && now >= comp.NextHeavyEpisodeTime;
        var mediumReady = comp.SeverityStage >= 1 && now >= comp.NextMediumEpisodeTime;
        var lightReady = comp.SeverityStage >= 0 && now >= comp.NextLightEpisodeTime;

        if (!heavyReady && !mediumReady && !lightReady)
            return;

        if (!_sharedSchizo.CanTriggerEpisode(ent) || _sharedSchizo.HasActiveHallucination(ent.Owner, comp, now))
        {
            var retry = now + TimeSpan.FromSeconds(cfg.OverlapRetryDelay);
            if (heavyReady)
                comp.NextHeavyEpisodeTime = retry;
            if (mediumReady)
                comp.NextMediumEpisodeTime = retry;
            if (lightReady)
                comp.NextLightEpisodeTime = retry;
            return;
        }

        var intervalMult = comp.SeverityStage >= cfg.MaxSeverityStage ? cfg.Stage4IntervalMultiplier : 1f;

        if (heavyReady)
        {
            comp.NextHeavyEpisodeTime = now + TimeSpan.FromSeconds(cfg.HeavyEpisodeInterval * intervalMult);
            if (TryTriggerTierEpisode(ent, session, HallucinationTier.Heavy))
            {
                if (mediumReady)
                    comp.NextMediumEpisodeTime = now + TimeSpan.FromSeconds(cfg.MediumEpisodeInterval * intervalMult);
                if (lightReady)
                    comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(cfg.LightEpisodeInterval * intervalMult);
                return;
            }
        }

        if (mediumReady)
        {
            comp.NextMediumEpisodeTime = now + TimeSpan.FromSeconds(cfg.MediumEpisodeInterval * intervalMult);
            if (TryTriggerTierEpisode(ent, session, HallucinationTier.Medium))
            {
                if (lightReady)
                    comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(cfg.LightEpisodeInterval * intervalMult);
                return;
            }
        }

        if (lightReady)
        {
            comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(cfg.LightEpisodeInterval * intervalMult);
            TryTriggerTierEpisode(ent, session, HallucinationTier.Light);
        }
    }
    private void UpdateBrainTickle4Emotes(TimeSpan now)
    {
        var query = EntityQueryEnumerator<BrainTickle4Component>();
        while (query.MoveNext(out var uid, out var brainTickle))
        {
            if (now >= brainTickle.EndTime)
            {
                RemComp<BrainTickle4Component>(uid);
                continue;
            }

            if (now < brainTickle.NextEmoteTime)
                continue;

            var cfg = _proto.Index(brainTickle.Config);
            if (_status.HasStatusEffect(uid, cfg.SuppressionStatusEffect))
            {
                RemComp<BrainTickle4Component>(uid);
                continue;
            }

            var emote = _random.Pick(cfg.BrainTickle4Emotes);
            _chat.TryEmoteWithChat(uid, emote, ignoreActionBlocker: true);

            brainTickle.NextEmoteTime = now + TimeSpan.FromSeconds(cfg.BrainTickle4EmoteInterval);
        }
    }

    /// <summary>
    /// Проверяет, может ли персонаж в текущем состоянии получить эпизод галлюцинации.
    /// </summary>
    public bool CanTriggerEpisode(Entity<SchizophreniaComponent> ent)
    {
        return !_mobState.IsIncapacitated(ent.Owner);
    }
    private void OnGetVisMask(Entity<EyeComponent> ent, ref GetVisMaskEvent args)
    {
        if (_activeViewerLayers.TryGetValue(ent.Owner, out var layer) && layer != 0)
            args.VisibilityMask |= layer;
    }
    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (!TryComp<SchizophreniaComponent>(args.Entity, out var comp))
            return;

        if (comp.PersonalVisibilityLayer != 0 && TryComp<EyeComponent>(args.Entity, out var eye))
            _eye.SetVisibilityMask(args.Entity, eye.VisibilityMask | comp.PersonalVisibilityLayer, eye);

        UpdateSeverityAlert(args.Entity, comp);
    }
    private void UpdateSeverityAndTreatment(Entity<SchizophreniaComponent> ent, TimeSpan now, float frameTime)
    {
        var comp = ent.Comp;
        var cfg = _proto.Index(comp.Config);
        if (!_alerts.IsShowingAlert(ent.Owner, cfg.SeverityAlert))
            UpdateSeverityAlert(ent.Owner, comp);

        if (_status.HasStatusEffect(ent.Owner, cfg.SuppressionStatusEffect) &&
            _status.TryGetTime(ent.Owner, cfg.SuppressionStatusEffect, out var effectData) &&
            effectData.EndEffectTime != null)
        {
            var endTime = effectData.EndEffectTime.Value;
            var prevEnd = comp.LastSuppressionEndTime > now ? comp.LastSuppressionEndTime : now;

            // Если метаболизм добавил время защиты на 4-й стадии — урезаем даже первый прирост (например, 60с -> 10с)
            if (comp.SeverityStage >= cfg.MaxSeverityStage && endTime > prevEnd)
            {
                var added = endTime - prevEnd;
                var scaledAdded = TimeSpan.FromSeconds(added.TotalSeconds * cfg.Stage4SuppressionGainMultiplier);
                endTime = prevEnd + scaledAdded;
                _status.TrySetTime(ent.Owner, cfg.SuppressionStatusEffect, endTime);
            }

            // Ограничиваем максимальное накопление защиты от большой дозы
            var maxEnd = now + TimeSpan.FromSeconds(cfg.MaxSuppressionDuration);
            if (endTime > maxEnd)
            {
                endTime = maxEnd;
                _status.TrySetTime(ent.Owner, cfg.SuppressionStatusEffect, endTime);
            }

            comp.LastSuppressionEndTime = endTime;

            // Пока лекарство активно, болезнь не прогрессирует на 0–1 стадиях и замедляется на 2–3
            if (comp.NextStageIncreaseTime != TimeSpan.Zero && comp.SeverityStage < cfg.MaxSeverityStage)
            {
                var delay = comp.SeverityStage <= 1 ? frameTime : frameTime * 0.5f;
                comp.NextStageIncreaseTime += TimeSpan.FromSeconds(delay);
            }
        }
        else
        {
            comp.LastSuppressionEndTime = TimeSpan.Zero;
        }

        if (comp.SeverityStage >= cfg.MaxSeverityStage)
            return;

        if (now >= comp.NextStageIncreaseTime)
        {
            comp.SeverityStage++;
            Dirty(ent.Owner, comp);
            ScheduleNextStageIncrease(comp, now);
            UpdateSeverityAlert(ent.Owner, comp);

            if (comp.SeverityStage >= cfg.MaxSeverityStage)
                ScheduleNextSocialSymptom(comp, now);
        }
    }

    private void ResetToStageZero(Entity<SchizophreniaComponent> ent, TimeSpan now)
    {
        var comp = ent.Comp;
        var cfg = _proto.Index(comp.Config);
        comp.SeverityStage = 0;
        comp.EctShocksApplied = 0;
        comp.NextSocialSymptomTime = TimeSpan.Zero;
        comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(cfg.InitialGracePeriod);
        comp.NextMediumEpisodeTime = now + TimeSpan.FromSeconds(cfg.MediumEpisodeInterval);
        comp.NextHeavyEpisodeTime = now + TimeSpan.FromSeconds(cfg.HeavyEpisodeInterval);
        _status.TryRemoveStatusEffect(ent.Owner, cfg.SuppressionStatusEffect);

        Dirty(ent.Owner, comp);
        ScheduleNextStageIncrease(comp, now);
        UpdateSeverityAlert(ent.Owner, comp);
    }

    private void ScheduleNextSocialSymptom(SchizophreniaComponent comp, TimeSpan now)
    {
        var cfg = _proto.Index(comp.Config);
        var delay = _random.NextFloat(cfg.MinSocialSymptomInterval, cfg.MaxSocialSymptomInterval);
        comp.NextSocialSymptomTime = now + TimeSpan.FromSeconds(delay);
    }

    private void ScheduleNextStageIncrease(SchizophreniaComponent comp, TimeSpan now)
    {
        var cfg = _proto.Index(comp.Config);
        if (comp.SeverityStage >= cfg.MaxSeverityStage || cfg.StageProgressionIntervals.Count == 0)
        {
            comp.NextStageIncreaseTime = TimeSpan.Zero;
            return;
        }

        var idx = Math.Clamp((int)comp.SeverityStage, 0, cfg.StageProgressionIntervals.Count - 1);
        comp.NextStageIncreaseTime = now + TimeSpan.FromSeconds(cfg.StageProgressionIntervals[idx]);
    }

    private void UpdateSeverityAlert(EntityUid uid, SchizophreniaComponent comp)
    {
        var cfg = _proto.Index(comp.Config);
        _alerts.ShowAlert(uid, cfg.SeverityAlert, comp.SeverityStage);
    }


    private void UpdateCultistAbduction(Entity<SchizophreniaComponent> ent, TimeSpan now)
    {
        var comp = ent.Comp;
        var cfg = _proto.Index(comp.Config);
        if (comp.CultistAbductionEndTime == TimeSpan.Zero || now < comp.CultistAbductionEndTime)
            return;

        EndCultistAbduction(ent.Owner, comp, screamOnWake: true);
    }

    private bool TryTriggerTierEpisode(
        Entity<SchizophreniaComponent> ent,
        ICommonSession session,
        HallucinationTier tier,
        bool ignoreChance = false)
    {
        var comp = ent.Comp;
        var cfg = _proto.Index(comp.Config);
        var chance = tier switch
        {
            HallucinationTier.Light => cfg.LightEpisodeChance,
            HallucinationTier.Medium => cfg.MediumEpisodeChance,
            HallucinationTier.Heavy => cfg.HeavyEpisodeChance,
            _ => 1f
        };

        if (!ignoreChance && !_random.Prob(chance))
            return false;

        var candidates = BuildCandidatesForTier(ent.Owner, comp, tier);
        if (candidates.Count == 0)
            return false;

        var chosen = _random.Pick(candidates);
        if (!TriggerHallucinationByType(ent.Owner, comp, session, chosen, recordRoundLimit: true))
            return false;

        return true;
    }

    private List<HallucinationType> BuildCandidatesForTier(EntityUid viewer, SchizophreniaComponent comp, HallucinationTier tier)
    {
        var source = tier switch
        {
            HallucinationTier.Light => LightHallucinations,
            HallucinationTier.Medium => MediumHallucinations,
            HallucinationTier.Heavy => HeavyHallucinations,
            _ => LightHallucinations
        };

        var result = new List<HallucinationType>(source.Length);
        foreach (var type in source)
        {
            if (OneTimePerRoundEvents.Contains(type) && comp.TriggeredOneTimeEvents.Contains(type))
                continue;

            if (type == HallucinationType.BrainTickle && comp.UsedBrainTickleVariants.Count >= 4)
                continue;

            var cfg = _proto.Index(comp.Config);

            if (type == HallucinationType.PhantomAirlockSteps && _sharedSchizo.HasOtherPlayersNearby(viewer, cfg.EmptyAreaRadius))
                continue;

            if (type == HallucinationType.SpaceTeleport && !_random.Prob(cfg.SpaceHallucinationWeightChance))
                continue;

            result.Add(type);
        }

        return result;
    }
    private void ClearSameFaceOverride(EntityUid target)
    {
        if (!_activeSameFace.Remove(target, out var state))
            return;

        if (state.Template is { } tpl && Exists(tpl) && state.Session.Status != SessionStatus.Disconnected)
            _pvs.RemoveSessionOverride(tpl, state.Session);
    }

    private int PickAvailableBrainTickleVariant(SchizophreniaComponent comp, bool recordRoundLimit)
    {
        var cfg = _proto.Index(comp.Config);
        var available = new List<int>(4);
        for (var i = 1; i <= 4; i++)
        {
            if (!comp.UsedBrainTickleVariants.Contains(i))
                available.Add(i);
        }

        if (available.Count == 0)
            return _random.Next(1, 5);

        var picked = _random.Pick(available);
        if (recordRoundLimit)
            comp.UsedBrainTickleVariants.Add(picked);

        return picked;
    }

}
