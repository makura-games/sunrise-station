using Content.Server.Chat.Systems;
using Content.Server.Popups;
using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Medical;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Pointing;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Robust.Shared.Player;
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
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private VomitSystem _vomit = default!;
    [Dependency] private StatusEffectsSystem _status = default!;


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
        HallucinationType.BrainTickle
    ];

    private static readonly HallucinationType[] HeavyHallucinations =
    [
        HallucinationType.BloodyCorpses,
        HallucinationType.FakeSuicide
    ];

    private static readonly HashSet<HallucinationType> OneTimePerRoundEvents =
    [
        HallucinationType.SpaceTeleport,
        HallucinationType.BloodyCorpses,
        HallucinationType.FakeSuicide
    ];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeNetworkEvent<SchizophreniaAdminActionEvent>(OnAdminActionEvent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateHallucinations(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<SchizophreniaComponent, ActorComponent>();
        while (query.MoveNext(out var uid, out var comp, out var actor))
        {
            if (comp.NeedsFlavorReroll)
            {
                comp.NeedsFlavorReroll = false;
                RollNextHallucinationFlavor((uid, comp));
            }
            UpdateSeverityAndTreatment((uid, comp), now);
            ProcessTierTimers((uid, comp), actor.PlayerSession, now);
            UpdateCultistAbduction((uid, comp), now);
        }
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<SchizophreniaComponent> ent, ref ComponentStartup args)
    {
        var now = _timing.CurTime;
        ent.Comp.SeverityStage = 0;
        ent.Comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(ent.Comp.InitialGracePeriod);
        ent.Comp.NextMediumEpisodeTime = now + TimeSpan.FromSeconds(ent.Comp.MediumEpisodeInterval);
        ent.Comp.NextHeavyEpisodeTime = now + TimeSpan.FromSeconds(ent.Comp.HeavyEpisodeInterval);

        ScheduleNextStageIncrease(ent.Comp, now);
        RollNextHallucinationFlavor(ent);
        UpdateSeverityAlert(ent.Owner, ent.Comp);
        ResetToStageZero(ent, _timing.CurTime);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<SchizophreniaComponent> ent, ref ComponentShutdown args)
    {
        _alerts.ClearAlert(ent.Owner, ent.Comp.SeverityAlert);
        CleanupAllHallucinationsForViewer(ent.Owner);

        if (TryComp<ActorComponent>(ent.Owner, out var actor))
            RaiseNetworkEvent(new SchizophreniaClearEffectsEvent(), actor.PlayerSession);
    }

    [SubscribeLocalEvent]
    private void OnSleepStateChanged(Entity<SchizophreniaComponent> ent, ref SleepStateChangedEvent args)
    {
        if (!args.FellAsleep)
            return;

        var comp = ent.Comp;
        var now = _timing.CurTime;

        if (comp.SeverityStage < comp.CultistAbductionMinStage)
            return;

        if (now < comp.NextCultistAbductionCheckTime || now < comp.SuppressionEndTime || HasActiveHallucination(ent.Owner, comp, now))
            return;

        if (!TryComp<ActorComponent>(ent.Owner, out var actor))
            return;

        comp.NextCultistAbductionCheckTime = now + TimeSpan.FromSeconds(comp.CultistAbductionCooldown);

        if (!_random.Prob(comp.CultistAbductionChance))
            return;

        TriggerHallucinationByType(ent.Owner, comp, actor.PlayerSession, HallucinationType.CultistAbduction);
    }

    [SubscribeLocalEvent(before: [typeof(SleepingSystem)])]
    private void OnWakeActionAttempt(Entity<SchizophreniaComponent> ent, ref WakeActionEvent args)
    {
        if (_timing.CurTime < ent.Comp.CultistAbductionEndTime)
            args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnDamageModify(Entity<DamageableComponent> ent, ref DamageModifyEvent args)
    {
        if (args.Origin == null)
            return;

        var origin = args.Origin.Value;
        if (HasComp<HallucinationEntityComponent>(origin) ||
            HasComp<HallucinationEntityComponent>(Transform(origin).ParentUid))
        {
            args.Damage = new();
        }
    }

    [SubscribeLocalEvent]
    private void OnHallucinationPointed(Entity<HallucinationEntityComponent> ent, ref PointingAttemptEvent args)
    {
        if (ent.Comp.DespawnOnHit)
            CleanupHallucination(ent.Owner);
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
        if (ent.Comp.SeverityStage < ent.Comp.MaxSeverityStage)
            return;

        if (!TryComp<SleepingComponent>(ent.Owner, out var sleeping))
            return;

        sleeping.WakeThreshold = FixedPoint2.New(2);
        Dirty(ent.Owner, sleeping);

        ent.Comp.EctShocksApplied++;

        if (ent.Comp.EctShocksApplied < ent.Comp.EctShocksRequired)
        {
            _popup.PopupEntity(
                Loc.GetString("schizophrenia-ect-progress",
                    ("target", Identity.Entity(ent.Owner, EntityManager)),
                    ("current", ent.Comp.EctShocksApplied),
                    ("required", ent.Comp.EctShocksRequired)),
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
    private void OnExamined(Entity<SchizophreniaComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (ent.Comp.SeverityStage != ent.Comp.MaxSeverityStage)
            return;

        args.PushMarkup(Loc.GetString("schizophrenia-examine-critical", ("target", Identity.Entity(ent.Owner, EntityManager))));
    }
    [SubscribeLocalEvent]
    private void OnBeforeDefibrillatorZaps(Entity<SchizophreniaComponent> ent, ref TargetBeforeDefibrillatorZapsEvent args)
    {
        // Временно повышаем порог пробуждения от урона, чтобы пациент не просыпался от разряда во время ЭСТ
        if (ent.Comp.SeverityStage == ent.Comp.MaxSeverityStage && TryComp<SleepingComponent>(ent.Owner, out var sleeping))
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
        if (comp.HallucinationFlavors.Count == 0 || !_random.Prob(comp.FlavorHallucinationChance))
        {
            comp.NextHallucinationFlavor = null;
        }
        else
        {
            comp.NextHallucinationFlavor = _random.Pick(comp.HallucinationFlavors);
        }

        Dirty(ent);
    }
    private void OnPlayerDetached(PlayerDetachedEvent args)
    {
        CleanupAllHallucinationsForViewer(args.Entity);
        RaiseNetworkEvent(new SchizophreniaClearEffectsEvent(), args.Player);
    }

    private bool CanTriggerEpisode(Entity<SchizophreniaComponent> ent)
    {
        return !_mobState.IsIncapacitated(ent.Owner);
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

        switch (type)
        {
            case HallucinationType.SpaceTeleport:
                duration = _random.NextFloat(comp.MinSpaceDuration, comp.MaxSpaceDuration);
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), duration), session);
                break;

            case HallucinationType.EnemyAppear:
                duration = comp.MaxAttackerDuration;
                if (!TrySpawnServerAttacker(target, comp, isCritter: false))
                    return false;
                break;

            case HallucinationType.CritterAttack:
                duration = comp.MaxAttackerDuration;
                if (!TrySpawnServerAttacker(target, comp, isCritter: true))
                    return false;
                break;

            case HallucinationType.FakeSuicide:
                duration = comp.FakeSuicideWaitTimeout;
                if (!SpawnFakeSuicide(target, comp))
                    return false;
                break;

            case HallucinationType.EyeInterface:
                duration = _random.NextFloat(comp.MinEyeUiDuration, comp.MaxEyeUiDuration);
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), duration, customText), session);
                duration += comp.EyeUiFadeOutDuration;
                break;

            case HallucinationType.RusherPhantom:
                duration = comp.RusherMaxDuration;
                if (!SpawnRusherPhantom(target, comp))
                    return false;
                break;

            case HallucinationType.SpeechReplace:
                duration = comp.SpeechReplaceDuration;
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), duration, customText), session);
                break;

            case HallucinationType.BrainTickle:
                variant = PickAvailableBrainTickleVariant(comp, recordRoundLimit);
                duration = variant switch
                {
                    1 => comp.BrainTickle1Duration,
                    2 => comp.BrainTickle2Duration,
                    3 => comp.BrainTickle3Duration,
                    _ => comp.BrainTickle4Duration
                };
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), duration, customText, variant), session);

                if (variant == 4)
                {
                    _vomit.Vomit(target);
                    _stun.TryUpdateParalyzeDuration(target, TimeSpan.FromSeconds(comp.BrainTickle4StunDuration));
                    duration = Math.Max(duration, comp.BrainTickle4StunDuration);
                }
                break;

            case HallucinationType.BloodyCorpses:
                var corpsesDuration = _random.NextFloat(comp.MinCorpsesDuration, comp.MaxCorpsesDuration);
                if (!SpawnBloodyCorpses(target, comp, corpsesDuration))
                    return false;
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), corpsesDuration), session);
                duration = corpsesDuration + comp.CorpsesFadeOutDuration;
                break;

            case HallucinationType.PhantomAirlockSteps:
                duration = 0.45f + comp.PhantomStepCount * comp.PhantomStepInterval + 1.5f;
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), 0f, customText), session);
                break;

            case HallucinationType.TeslaApproach:
                duration = comp.PhantomTeslaMaxDuration;
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), 0f, customText), session);
                break;
            case HallucinationType.CultistAbduction:
                var targetComp = EnsureComp<SchizophreniaComponent>(target);
                duration = targetComp.CultistAbductionDuration;
                if (!SpawnCultistAbduction(target, targetComp))
                    return false;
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
        if (comp.SeverityStage <= 0)
            return;

        // Пока действует лекарство — галлюцинации и социальные попапы заглушены
        if (now < comp.SuppressionEndTime)
            return;

        // Социальные попапы для окружающих на 4-й стадии
        if (comp.SeverityStage >= comp.MaxSeverityStage &&
            comp.NextSocialSymptomTime != TimeSpan.Zero &&
            now >= comp.NextSocialSymptomTime)
        {
            ScheduleNextSocialSymptom(comp, now);

            if (CanTriggerEpisode(ent) && !HasActiveHallucination(ent.Owner, comp, now) && comp.SocialSymptomPhraseCount > 0)
            {
                var idx = _random.Next(1, comp.SocialSymptomPhraseCount + 1);
                _popup.PopupEntity(
                    Loc.GetString($"schizophrenia-social-popup-{idx}", ("target", Identity.Entity(ent.Owner, EntityManager))),
                    ent.Owner,
                    PopupType.SmallCaution);
            }
        }

        var heavyReady = comp.SeverityStage >= 3 && now >= comp.NextHeavyEpisodeTime;
        var mediumReady = comp.SeverityStage >= 2 && now >= comp.NextMediumEpisodeTime;
        var lightReady = comp.SeverityStage >= 1 && now >= comp.NextLightEpisodeTime;

        if (!heavyReady && !mediumReady && !lightReady)
            return;

        if (!CanTriggerEpisode(ent) || HasActiveHallucination(ent.Owner, comp, now))
        {
            var retry = now + TimeSpan.FromSeconds(comp.OverlapRetryDelay);
            if (heavyReady)
                comp.NextHeavyEpisodeTime = retry;
            if (mediumReady)
                comp.NextMediumEpisodeTime = retry;
            if (lightReady)
                comp.NextLightEpisodeTime = retry;
            return;
        }

        var intervalMult = comp.SeverityStage >= comp.MaxSeverityStage ? comp.Stage4IntervalMultiplier : 1f;

        if (heavyReady)
        {
            comp.NextHeavyEpisodeTime = now + TimeSpan.FromSeconds(comp.HeavyEpisodeInterval * intervalMult);
            if (TryTriggerTierEpisode(ent, session, HallucinationTier.Heavy))
            {
                if (mediumReady)
                    comp.NextMediumEpisodeTime = now + TimeSpan.FromSeconds(comp.OverlapRetryDelay);
                if (lightReady)
                    comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(comp.OverlapRetryDelay);
                return;
            }
        }

        if (mediumReady)
        {
            comp.NextMediumEpisodeTime = now + TimeSpan.FromSeconds(comp.MediumEpisodeInterval * intervalMult);
            if (TryTriggerTierEpisode(ent, session, HallucinationTier.Medium))
            {
                if (lightReady)
                    comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(comp.OverlapRetryDelay);
                return;
            }
        }

        if (lightReady)
        {
            comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(comp.LightEpisodeInterval * intervalMult);
            TryTriggerTierEpisode(ent, session, HallucinationTier.Light);
        }
    }
    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (!TryComp<SchizophreniaComponent>(args.Entity, out var comp))
            return;

        if (comp.PersonalVisibilityLayer != 0 && TryComp<EyeComponent>(args.Entity, out var eye))
            _eye.SetVisibilityMask(args.Entity, eye.VisibilityMask | comp.PersonalVisibilityLayer, eye);

        UpdateSeverityAlert(args.Entity, comp);
    }
    private void UpdateSeverityAndTreatment(Entity<SchizophreniaComponent> ent, TimeSpan now)
    {
        var comp = ent.Comp;
        if (!_alerts.IsShowingAlert(ent.Owner, comp.SeverityAlert))
            UpdateSeverityAlert(ent.Owner, comp);

        if (now < comp.NextBloodstreamCheckTime)
            return;

        comp.NextBloodstreamCheckTime = now + TimeSpan.FromSeconds(1f);

        if (HasTreatmentReagentInBlood(ent.Owner, comp))
        {
            var wasSuppressed = now < comp.SuppressionEndTime;
            var suppressDur = comp.SeverityStage >= comp.MaxSeverityStage
                ? comp.Stage4SuppressionDuration
                : comp.NormalSuppressionDuration;

            comp.SuppressionEndTime = now + TimeSpan.FromSeconds(suppressDur);
            Dirty(ent.Owner, comp);

            if (!wasSuppressed)
            {
                if (comp.SeverityStage <= 1)
                {
                    // На 0–1 стадиях лекарство полностью перезапускает таймер текущей стадии
                    ScheduleNextStageIncrease(comp, now);
                }
                else if (comp.SeverityStage < comp.MaxSeverityStage)
                {
                    // На 2–3 стадиях лекарство замедляет прогрессию болезни
                    comp.NextStageIncreaseTime += TimeSpan.FromSeconds(comp.LateStageProgressionDelay);
                }
            }
        }

        if (comp.SeverityStage >= comp.MaxSeverityStage)
            return;

        if (now >= comp.NextStageIncreaseTime)
        {
            comp.SeverityStage++;
            Dirty(ent.Owner, comp);
            ScheduleNextStageIncrease(comp, now);
            UpdateSeverityAlert(ent.Owner, comp);

            if (comp.SeverityStage >= comp.MaxSeverityStage)
                ScheduleNextSocialSymptom(comp, now);
        }
    }
    private void ResetToStageZero(Entity<SchizophreniaComponent> ent, TimeSpan now)
    {
        var comp = ent.Comp;
        comp.SeverityStage = 0;
        comp.EctShocksApplied = 0;
        comp.SuppressionEndTime = TimeSpan.Zero;
        comp.NextSocialSymptomTime = TimeSpan.Zero;
        comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(comp.InitialGracePeriod);
        comp.NextMediumEpisodeTime = now + TimeSpan.FromSeconds(comp.MediumEpisodeInterval);
        comp.NextHeavyEpisodeTime = now + TimeSpan.FromSeconds(comp.HeavyEpisodeInterval);

        Dirty(ent.Owner, comp);
        ScheduleNextStageIncrease(comp, now);
        UpdateSeverityAlert(ent.Owner, comp);
    }

    private void ScheduleNextSocialSymptom(SchizophreniaComponent comp, TimeSpan now)
    {
        var delay = _random.NextFloat(comp.MinSocialSymptomInterval, comp.MaxSocialSymptomInterval);
        comp.NextSocialSymptomTime = now + TimeSpan.FromSeconds(delay);
    }

    private bool HasTreatmentReagentInBlood(EntityUid uid, SchizophreniaComponent comp)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var bloodstream))
            return false;

        if (!_solution.TryGetSolution(uid, bloodstream.BloodSolutionName, out _, out var bloodSol))
            return false;

        return bloodSol.GetTotalPrototypeQuantity(comp.TreatmentReagent.Id) > FixedPoint2.Zero;
    }

    private void ScheduleNextStageIncrease(SchizophreniaComponent comp, TimeSpan now)
    {
        if (comp.SeverityStage >= comp.MaxSeverityStage || comp.StageProgressionIntervals.Count == 0)
        {
            comp.NextStageIncreaseTime = TimeSpan.Zero;
            return;
        }

        var idx = Math.Clamp((int)comp.SeverityStage, 0, comp.StageProgressionIntervals.Count - 1);
        comp.NextStageIncreaseTime = now + TimeSpan.FromSeconds(comp.StageProgressionIntervals[idx]);
    }

    private void UpdateSeverityAlert(EntityUid uid, SchizophreniaComponent comp)
    {
        _alerts.ShowAlert(uid, comp.SeverityAlert, comp.SeverityStage);
    }

    private bool HasActiveHallucination(EntityUid viewer, SchizophreniaComponent comp, TimeSpan now)
    {
        if (now < comp.ActiveHallucinationEndTime)
            return true;

        var query = EntityQueryEnumerator<HallucinationEntityComponent>();
        while (query.MoveNext(out _, out var hallu))
        {
            if (hallu.Viewer == viewer)
                return true;
        }

        return false;
    }
    private void UpdateCultistAbduction(Entity<SchizophreniaComponent> ent, TimeSpan now)
    {
        var comp = ent.Comp;
        if (comp.CultistAbductionEndTime == TimeSpan.Zero || now < comp.CultistAbductionEndTime)
            return;

        comp.CultistAbductionEndTime = TimeSpan.Zero;
        CleanupAllHallucinationsForViewer(ent.Owner);

        _status.TryRemoveStatusEffect(ent.Owner, SleepingSystem.StatusEffectForcedSleeping);
        RemComp<SleepingComponent>(ent.Owner);

        _chat.TryEmoteWithChat(ent.Owner, comp.CultistWakeEmote, ignoreActionBlocker: true);
    }

    private bool TryTriggerTierEpisode(
        Entity<SchizophreniaComponent> ent,
        ICommonSession session,
        HallucinationTier tier,
        bool ignoreChance = false)
    {
        var comp = ent.Comp;
        var chance = tier switch
        {
            HallucinationTier.Light => comp.LightEpisodeChance,
            HallucinationTier.Medium => comp.MediumEpisodeChance,
            HallucinationTier.Heavy => comp.HeavyEpisodeChance,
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

            if (type == HallucinationType.PhantomAirlockSteps && HasOtherPlayersNearby(viewer, comp.EmptyAreaRadius))
                continue;

            if (type == HallucinationType.SpaceTeleport && !_random.Prob(comp.SpaceHallucinationWeightChance))
                continue;

            result.Add(type);
        }

        return result;
    }

    private int PickAvailableBrainTickleVariant(SchizophreniaComponent comp, bool recordRoundLimit)
    {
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

    private bool HasOtherPlayersNearby(EntityUid player, float radius)
    {
        var coords = _transform.GetMapCoordinates(player);
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(coords, radius))
        {
            if (mob.Owner == player)
                continue;

            if (HasComp<ActorComponent>(mob.Owner) && !_mobState.IsDead(mob.Owner, mob.Comp))
                return true;
        }

        return false;
    }
}
