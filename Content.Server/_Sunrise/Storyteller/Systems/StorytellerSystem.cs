using System.Diagnostics.CodeAnalysis;
using Content.Server._Sunrise.StationMetrics;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.RoundEnd;
using Content.Server.StationEvents;
using Content.Server.StationEvents.Components;
using Content.Shared._Sunrise.Storyteller.Prototypes;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Random.Helpers;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.Storyteller.Systems;

/// <summary>
/// Управляет Рассказчиком: фазами, бюджетами угроз, выбором и запуском событий.
/// Состояние станции берёт из <see cref="StationMetricsSystem"/>.
/// </summary>
public sealed partial class StorytellerSystem : GameRuleSystem<StorytellerRuleComponent>
{
    /// <summary>
    /// Стресс, с которого прирост бюджетов замедляется.
    /// </summary>
    private const float SlowdownStress = 30f;

    /// <summary>
    /// Стресс, при котором Рассказчик принудительно даёт станции передышку.
    /// </summary>
    private const float ForcedRecoveryStress = 55f;

    private const float SlowdownBudgetModifier = 0.5f;

    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private EventManagerSystem _eventManager = default!;
    [Dependency] private StationMetricsSystem _stationMetrics = default!;

    private TimeSpan _lastStarvationWarningTime = TimeSpan.Zero;

    public override void Initialize()
    {
        base.Initialize();

        InitializeMetrics();
        InitializeAI();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _lastStarvationWarningTime = TimeSpan.Zero;
    }

    public bool ForceTriggerEvent(string eventId)
    {
        var query = EntityQueryEnumerator<StorytellerRuleComponent>();
        if (!query.MoveNext(out var uid, out var comp))
            return false;

        if (!ProtoMan.TryIndex<EntityPrototype>(eventId, out var proto))
            return false;

        if (!ProtoMan.TryIndex<StorytellerMetadataPrototype>(eventId, out var metadata))
            return false;

        TriggerEvent((uid, comp), proto, metadata);
        return true;
    }

    protected override void Added(EntityUid uid, StorytellerRuleComponent component, GameRuleComponent gameRule, GameRuleAddedEvent args)
    {
        base.Added(uid, component, gameRule, args);

        component.NextCheckTime = Timing.CurTime + TimeSpan.FromSeconds(10);
        component.LastAnyEventTime = Timing.CurTime;
        component.LastHelpfulEventTime = Timing.CurTime;
        component.LastNeutralEventTime = Timing.CurTime;
        component.LastMajorEventTime = Timing.CurTime;

        component.PacingState = StorytellerPacingState.Relaxation;
        component.ThreatBudget = 30f;
        component.MajorThreatBudget = 30f;

        if (component.ConfiguredStorytellerType.HasValue)
        {
            component.StorytellerType = component.ConfiguredStorytellerType.Value;
        }
        else
        {
            component.StorytellerType = _random.Pick(new[] { StorytellerType.Calm, StorytellerType.Classic, StorytellerType.Insane });
        }

        if (ProtoMan.TryIndex<StorytellerTypePrototype>(component.StorytellerType.ToString(), out var typeProto))
        {
            component.GlobalEventCooldownMinutes = typeProto.GlobalEventCooldownMinutes;
            component.HelpfulEventCooldownMinutes = typeProto.HelpfulEventCooldownMinutes;
            component.NeutralEventCooldownMinutes = typeProto.NeutralEventCooldownMinutes;
            component.MajorEventCooldownMinutes = typeProto.MajorEventCooldownMinutes;
        }

        component.StateTransitionTime = GetRelaxationEnd(typeProto);

        if (GameTicker.RunLevel == GameRunLevel.PreRoundLobby &&
            !GameTicker.IsGameRuleAdded<SecretRuleComponent>() &&
            component.RoundstartSecretChance > 0f &&
            _random.Prob(component.RoundstartSecretChance))
        {
            GameTicker.AddGameRule(component.RoundstartSecretRule);
        }
    }

    protected override void Started(EntityUid uid, StorytellerRuleComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);
        LogStorytellerState(component, null);

        component.LastAnyEventTime = Timing.CurTime;
        component.LastHelpfulEventTime = Timing.CurTime;
        component.LastNeutralEventTime = Timing.CurTime;
        component.LastMajorEventTime = Timing.CurTime;
    }

    protected override void ActiveTick(EntityUid uid, StorytellerRuleComponent component, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);

        var budgetModifier = 1f;
        var maxBudgetModifier = 1f;
        if (ProtoMan.TryIndex<StorytellerTypePrototype>(component.StorytellerType.ToString(), out var typeProto))
        {
            budgetModifier = typeProto.BudgetModifier;
            maxBudgetModifier = typeProto.MaxBudgetModifier;
        }

        var baseInc = component.BaseBudgetPerSecond * frameTime * budgetModifier;
        var maxBudget = component.MaxThreatBudget * maxBudgetModifier;

        // Стресс только тормозит: при кризисе угрозы копятся медленнее.
        var stressModifier = component.CrewStress < SlowdownStress ? 1f : SlowdownBudgetModifier;
        component.ThreatBudget = MathF.Min(maxBudget, component.ThreatBudget + baseInc * stressModifier);
        component.MajorThreatBudget = MathF.Min(maxBudget, component.MajorThreatBudget + baseInc * stressModifier);

        // Check pacing state transitions
        if (Timing.CurTime >= component.StateTransitionTime)
        {
            TransitionPacingState(component);
        }

        // Periodic evaluation
        if (Timing.CurTime >= component.NextCheckTime)
        {
            var interval = _cfg.GetCVar(SunriseCCVars.StorytellerCheckInterval);
            component.NextCheckTime = Timing.CurTime + TimeSpan.FromSeconds(interval);
            EvaluateStoryteller((uid, component));
        }
    }

    private TimeSpan GetRelaxationEnd(StorytellerTypePrototype? type)
    {
        var minutes = _random.NextFloat(type?.RelaxationMinMinutes ?? 20f, type?.RelaxationMaxMinutes ?? 40f);
        return Timing.CurTime + TimeSpan.FromMinutes(minutes * (type?.DurationMultiplier ?? 1f));
    }

    private void TransitionPacingState(StorytellerRuleComponent comp)
    {
        var oldState = comp.PacingState;

        var durationMult = 1f;
        var bldMin = 15f;
        var bldMax = 30f;
        var pkMin = 12f;
        var pkMax = 24f;
        var recMin = 10f;
        var recMax = 20f;

        if (ProtoMan.TryIndex<StorytellerTypePrototype>(comp.StorytellerType.ToString(), out var typeProto))
        {
            durationMult = typeProto.DurationMultiplier;
            bldMin = typeProto.BuildUpMinMinutes;
            bldMax = typeProto.BuildUpMaxMinutes;
            pkMin = typeProto.PeakMinMinutes;
            pkMax = typeProto.PeakMaxMinutes;
            recMin = typeProto.RecoveryMinMinutes;
            recMax = typeProto.RecoveryMaxMinutes;
        }

        switch (comp.PacingState)
        {
            case StorytellerPacingState.Relaxation:
                comp.PacingState = StorytellerPacingState.BuildUp;
                comp.StateTransitionTime = Timing.CurTime + TimeSpan.FromMinutes(_random.NextFloat(bldMin, bldMax) * durationMult);
                ScheduleMajorCalm(comp);
                break;
            case StorytellerPacingState.BuildUp:
                comp.PacingState = StorytellerPacingState.Peak;
                comp.StateTransitionTime = Timing.CurTime + TimeSpan.FromMinutes(_random.NextFloat(pkMin, pkMax) * durationMult);
                break;
            case StorytellerPacingState.Peak:
                comp.PacingState = StorytellerPacingState.Recovery;
                comp.StateTransitionTime = Timing.CurTime + TimeSpan.FromMinutes(_random.NextFloat(recMin, recMax) * durationMult);
                break;
            case StorytellerPacingState.Recovery:
                comp.PacingState = StorytellerPacingState.Relaxation;
                comp.StateTransitionTime = GetRelaxationEnd(typeProto);
                break;
        }

        LogStorytellerState(comp, oldState);
    }

    /// <summary>
    /// Назначает единственный за цикл запуск MajorCalm на случайный момент фазы BuildUp.
    /// Если подходящего события в этот момент нет, слот остаётся открытым до конца Peak.
    /// </summary>
    private void ScheduleMajorCalm(StorytellerRuleComponent comp)
    {
        var buildUpDuration = comp.StateTransitionTime - Timing.CurTime;
        comp.MajorCalmPending = true;
        comp.NextMajorCalmTime = Timing.CurTime + buildUpDuration * _random.NextFloat();
    }

    private void ForceRecoveryState(StorytellerRuleComponent comp)
    {
        var oldState = comp.PacingState;
        var durationMult = 1f;
        var recMin = 10f;
        var recMax = 20f;

        if (ProtoMan.TryIndex<StorytellerTypePrototype>(comp.StorytellerType.ToString(), out var typeProto))
        {
            durationMult = typeProto.DurationMultiplier;
            recMin = typeProto.RecoveryMinMinutes;
            recMax = typeProto.RecoveryMaxMinutes;
        }

        comp.PacingState = StorytellerPacingState.Recovery;
        comp.StateTransitionTime = Timing.CurTime + TimeSpan.FromMinutes(_random.NextFloat(recMin, recMax) * durationMult);
        LogStorytellerState(comp, oldState);
    }

    private StationMetricsSnapshot RefreshCrewStress(StorytellerRuleComponent comp)
    {
        var metrics = GetStationMetrics(comp);
        comp.CrewStress = metrics.CrewStress;
        if (comp.CrewStress >= ForcedRecoveryStress && comp.PacingState != StorytellerPacingState.Recovery)
            ForceRecoveryState(comp);

        return metrics;
    }

    private void EvaluateStoryteller(Entity<StorytellerRuleComponent> entity)
    {
        var roundEndRequested = _roundEnd.IsRoundEndRequested();
        if (roundEndRequested)
        {
            return;
        }

        var metrics = RefreshCrewStress(entity.Comp);

        // Update Prometheus gauges
        UpdatePrometheusGauges(entity.Comp, metrics);

        // Loki structured logs
        LogTelemetryTick(entity.Comp, metrics);

        // AI storyteller branch
        if (_cfg.GetCVar(SunriseCCVars.StorytellerAiEnabled) && !string.IsNullOrWhiteSpace(_cfg.GetCVar(SunriseCCVars.StorytellerAiUrl)))
        {
            RequestAiEventRecommendation(entity, metrics);
            return;
        }

        // Default heuristic branch
        ExecuteHeuristicStoryteller(entity, metrics);
    }

    private void ExecuteHeuristicStoryteller(Entity<StorytellerRuleComponent> entity, StationMetricsSnapshot metrics)
    {
        if (!_cfg.GetCVar(CCVars.EventsEnabled))
        {
            if (Timing.CurTime - entity.Comp.LastDisabledWarningTime > TimeSpan.FromMinutes(5))
            {
                _sawmill.Warning($"Storyteller evaluated, but {CCVars.EventsEnabled.Name} is false! Events are disabled.");
                entity.Comp.LastDisabledWarningTime = Timing.CurTime;
            }
            return;
        }

        if (ExecuteMajorEventsFlow(entity, metrics) || ExecuteMajorCalmFlow(entity, metrics))
            return;

        ExecuteRegularEventsFlow(entity, metrics);
    }

    private bool IsGlobalCooldownReady(StorytellerRuleComponent comp)
    {
        return Timing.CurTime - comp.LastAnyEventTime >= TimeSpan.FromMinutes(comp.GlobalEventCooldownMinutes);
    }

    private bool IsMajorCooldownReady(StorytellerRuleComponent comp)
    {
        return Timing.CurTime - comp.LastMajorEventTime >= TimeSpan.FromMinutes(comp.MajorEventCooldownMinutes);
    }

    private bool IsMajorCalmReady(StorytellerRuleComponent comp)
    {
        return comp.MajorCalmPending && Timing.CurTime >= comp.NextMajorCalmTime;
    }

    private void ExecuteRegularEventsFlow(Entity<StorytellerRuleComponent> entity, StationMetricsSnapshot metrics)
    {
        if (!IsGlobalCooldownReady(entity.Comp))
            return;

        // Pacing & budget check
        var rollChance = 0f;
        switch (entity.Comp.PacingState)
        {
            case StorytellerPacingState.Relaxation:
                rollChance = 0.15f; // low pop/relaxing events
                break;
            case StorytellerPacingState.BuildUp:
                rollChance = 0.33f; // building events
                break;
            case StorytellerPacingState.Peak:
                rollChance = 0.66f;
                break;
            case StorytellerPacingState.Recovery:
                // Recovery is meant for quiet breathing room unless crew is severely stressed, in which case we trigger Helpful events
                rollChance = entity.Comp.CrewStress >= ForcedRecoveryStress ? 0.40f : 0.05f;
                break;
        }

        if (!_random.Prob(rollChance))
            return;

        var eligibleEvents = GetEligibleHeuristicEvents(entity.Comp, metrics, StorytellerEventSlot.Regular);
        if (eligibleEvents.Count == 0)
            return;

        // Weighted random pick
        var selected = PickEventFromEligible(entity.Comp, eligibleEvents);
        if (selected == null)
            return;

        TriggerEvent(entity, selected.Value.Item1, selected.Value.Item2);
    }

    private bool ExecuteMajorEventsFlow(Entity<StorytellerRuleComponent> entity, StationMetricsSnapshot metrics)
    {
        // При блокировке MajorAntag поток работает только ради явно разрешённых событий.
        var onlyAllowedEvents = ProtoMan.TryIndex<StorytellerTypePrototype>(entity.Comp.StorytellerType.ToString(), out var typeProto) &&
                                typeProto.BlockedThreatTypes.Contains(StorytellerThreatType.MajorAntag);
        if (onlyAllowedEvents && !HasAllowedMajorAntag(typeProto!))
            return false;

        if (!IsGlobalCooldownReady(entity.Comp))
            return false;

        if (!IsMajorCooldownReady(entity.Comp))
            return false;

        var rollChance = 0f;
        switch (entity.Comp.PacingState)
        {
            case StorytellerPacingState.Relaxation:
                rollChance = 0f;
                break;
            case StorytellerPacingState.BuildUp:
                rollChance = 0f;
                break;
            case StorytellerPacingState.Peak:
                rollChance = typeProto?.MajorEventPeakChance ?? 0.33f;
                break;
            case StorytellerPacingState.Recovery:
                rollChance = 0f;
                break;
        }

        if (rollChance <= 0f || !_random.Prob(rollChance))
            return false;

        var eligibleEvents = GetEligibleHeuristicEvents(entity.Comp, metrics, StorytellerEventSlot.MajorAntag);
        if (eligibleEvents.Count == 0)
        {
            // Недоступность немногих разрешённых событий ожидаема и не является голоданием пула.
            if (!onlyAllowedEvents)
                TryLogStarvation(entity.Comp, metrics);

            return false;
        }

        // Weighted random pick
        var selected = PickEventFromEligible(entity.Comp, eligibleEvents, entity.Comp.MajorThreatBudget);
        if (selected == null)
        {
            if (!onlyAllowedEvents)
                TryLogStarvation(entity.Comp, metrics, eligibleEvents);

            return false;
        }

        TriggerEvent(entity, selected.Value.Item1, selected.Value.Item2);
        return true;
    }

    /// <summary>
    /// Запускает MajorCalm из отдельного слота: не чаще раза за цикл фаз и без расхода общего бюджета.
    /// </summary>
    private bool ExecuteMajorCalmFlow(Entity<StorytellerRuleComponent> entity, StationMetricsSnapshot metrics)
    {
        var comp = entity.Comp;
        if (!IsMajorCalmReady(comp) || !IsGlobalCooldownReady(comp))
            return false;

        var eligible = GetEligibleHeuristicEvents(comp, metrics, StorytellerEventSlot.MajorCalm);
        if (PickEventFromEligible(comp, eligible) is not { } selected)
            return false;

        TriggerEvent(entity, selected.Item1, selected.Item2);
        return true;
    }

    private bool HasAllowedMajorAntag(StorytellerTypePrototype typeProto)
    {
        foreach (var eventId in typeProto.AllowedEvents)
        {
            if (!typeProto.BlockedEvents.Contains(eventId) &&
                ProtoMan.TryIndex<StorytellerMetadataPrototype>(eventId, out var metadata) &&
                metadata.ThreatType == StorytellerThreatType.MajorAntag)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Последний снимок метрик с силой станции, пересчитанной под масштабы текущего типа Рассказчика.
    /// </summary>
    private StationMetricsSnapshot GetStationMetrics(StorytellerRuleComponent comp)
    {
        var metrics = _stationMetrics.GetLatestMetrics();
        if (ProtoMan.TryIndex<StorytellerTypePrototype>(comp.StorytellerType.ToString(), out var typeProto))
        {
            StationMetricsFormulas.ApplyStationStrength(ref metrics, new StationStrengthScales(
                typeProto.StrengthArmedCrewCoefficient,
                typeProto.StrengthSecurityCoefficient,
                typeProto.StrengthCargoFullScale,
                typeProto.StrengthTechnologyFullScale,
                typeProto.StrengthMaterialsFullScale));
        }

        return metrics;
    }

    private Dictionary<EntityPrototype, StorytellerMetadataPrototype> GetEligibleHeuristicEvents(
        StorytellerRuleComponent comp,
        in StationMetricsSnapshot metrics,
        StorytellerEventSlot slot)
    {
        var result = new Dictionary<EntityPrototype, StorytellerMetadataPrototype>();
        ProtoMan.TryIndex<StorytellerTypePrototype>(comp.StorytellerType.ToString(), out var typeProto);

        foreach (var metadata in ProtoMan.EnumeratePrototypes<StorytellerMetadataPrototype>())
        {
            if (GetSlot(metadata.ThreatType) != slot || !TryGetEventPrototype(metadata, out var proto))
                continue;

            if (GetRejection(comp, metrics, typeProto, proto, metadata) == StorytellerEventRejection.None)
                result.Add(proto, metadata);
        }

        return result;
    }

    private bool TryGetEventPrototype(StorytellerMetadataPrototype metadata, [NotNullWhen(true)] out EntityPrototype? proto)
    {
        return ProtoMan.TryIndex(metadata.ID, out proto) && !proto.Abstract;
    }

    /// <summary>
    /// Проверяет все условия запуска события и возвращает первую причину отказа.
    /// </summary>
    private StorytellerEventRejection GetRejection(
        StorytellerRuleComponent comp,
        in StationMetricsSnapshot metrics,
        StorytellerTypePrototype? typeProto,
        EntityPrototype proto,
        StorytellerMetadataPrototype metadata)
    {
        var threat = metadata.ThreatType;

        if (typeProto != null &&
            (typeProto.BlockedEvents.Contains(proto.ID) ||
             typeProto.BlockedThreatTypes.Contains(threat) && !typeProto.AllowedEvents.Contains(proto.ID)))
            return StorytellerEventRejection.BlockedByType;

        if (threat == StorytellerThreatType.Helpful)
        {
            if (comp.PacingState != StorytellerPacingState.Recovery && comp.CrewStress < SlowdownStress)
                return StorytellerEventRejection.HelpNotNeeded;

            if (Timing.CurTime - comp.LastHelpfulEventTime < TimeSpan.FromMinutes(comp.HelpfulEventCooldownMinutes))
                return StorytellerEventRejection.CategoryCooldown;
        }
        else if (threat == StorytellerThreatType.Neutral &&
                 Timing.CurTime - comp.LastNeutralEventTime < TimeSpan.FromMinutes(comp.NeutralEventCooldownMinutes))
        {
            return StorytellerEventRejection.CategoryCooldown;
        }

        if (threat is StorytellerThreatType.MajorAntag or StorytellerThreatType.MajorCalm &&
            metrics.StationStrength < metadata.MinStationStrength)
            return StorytellerEventRejection.StationTooWeak;

        if (comp.CrewStress > metadata.MaxStress)
            return StorytellerEventRejection.CrewTooStressed;

        if (!IsAllowedInPhase(comp.PacingState, threat))
            return StorytellerEventRejection.PacingState;

        // MajorCalm ограничен отдельным слотом, а не бюджетом.
        var budget = threat switch
        {
            StorytellerThreatType.MajorAntag => comp.MajorThreatBudget,
            StorytellerThreatType.MinorAntag or StorytellerThreatType.MinorCalm => comp.ThreatBudget,
            _ => float.MaxValue,
        };
        if (metadata.ThreatCost > budget)
            return StorytellerEventRejection.Budget;

        if (!metadata.AllowRepeatWhileActive && GameTicker.IsGameRuleActive(proto.ID))
            return StorytellerEventRejection.AlreadyActive;

        return GetStationEventRejection(metrics.TotalPlayers, proto, metadata);
    }

    private StorytellerEventRejection GetStationEventRejection(
        int totalPlayers,
        EntityPrototype proto,
        StorytellerMetadataPrototype metadata)
    {
        var currentTime = GameTicker.RoundDuration();
        var lastTime = _eventManager.TimeSinceLastEvent(proto);
        var reoccurrenceDelay = metadata.ReoccurrenceDelayMinutes;

        var checkPlayers = !_cfg.GetCVar(SunriseCCVars.IgnorePresetPlayerLimits);
        if (checkPlayers && proto.TryComp<GameRuleComponent>(out var rule, EntityManager.ComponentFactory) && totalPlayers < rule.MinPlayers)
            return StorytellerEventRejection.NotEnoughPlayers;

        if (proto.TryComp<StationEventComponent>(out var stationEvent, EntityManager.ComponentFactory))
        {
            if (totalPlayers < stationEvent.MinimumPlayers)
                return StorytellerEventRejection.NotEnoughPlayers;

            if (currentTime.TotalMinutes < stationEvent.EarliestStart)
                return StorytellerEventRejection.TooEarly;

            if (stationEvent.MaxOccurrences is { } maxOccurrences && CountOccurrences(proto.ID) >= maxOccurrences)
                return StorytellerEventRejection.MaxOccurrences;

            if (_roundEnd.IsRoundEndRequested() && !stationEvent.OccursDuringRoundEnd)
                return StorytellerEventRejection.RoundEnd;

            reoccurrenceDelay = MathF.Max(reoccurrenceDelay, stationEvent.ReoccurrenceDelay);
        }

        if (lastTime != TimeSpan.Zero && currentTime.TotalMinutes < reoccurrenceDelay + lastTime.TotalMinutes)
            return StorytellerEventRejection.ReoccurrenceDelay;

        return StorytellerEventRejection.None;
    }

    private int CountOccurrences(string eventId)
    {
        var count = 0;
        foreach (var (_, ruleId) in GameTicker.AllPreviousGameRules)
        {
            if (ruleId == eventId)
                count++;
        }

        return count;
    }

    private static StorytellerEventSlot GetSlot(StorytellerThreatType threat)
    {
        return threat switch
        {
            StorytellerThreatType.MajorAntag => StorytellerEventSlot.MajorAntag,
            StorytellerThreatType.MajorCalm => StorytellerEventSlot.MajorCalm,
            _ => StorytellerEventSlot.Regular,
        };
    }

    private static bool IsAllowedInPhase(StorytellerPacingState state, StorytellerThreatType threat)
    {
        return state switch
        {
            StorytellerPacingState.Recovery =>
                threat is StorytellerThreatType.Helpful or StorytellerThreatType.Neutral,
            StorytellerPacingState.Relaxation =>
                threat is StorytellerThreatType.Helpful or StorytellerThreatType.Neutral or StorytellerThreatType.MinorCalm,
            // Бюджет MajorAntag в BuildUp копится для Peak.
            StorytellerPacingState.BuildUp => threat != StorytellerThreatType.MajorAntag,
            _ => true,
        };
    }

    private (EntityPrototype, StorytellerMetadataPrototype)? PickEventFromEligible(
        StorytellerRuleComponent comp,
        Dictionary<EntityPrototype, StorytellerMetadataPrototype> available,
        float? majorThreatBudget = null)
    {
        var weights = new Dictionary<EntityPrototype, float>(available.Count);
        foreach (var (proto, metadata) in available)
        {
            var weight = GetEventWeight(comp, proto, metadata, majorThreatBudget);
            if (weight > 0f)
                weights.Add(proto, weight);
        }

        if (weights.Count == 0)
            return null;

        var selected = _random.Pick(weights);
        return (selected, available[selected]);
    }

    private float GetEventWeight(
        StorytellerRuleComponent comp,
        EntityPrototype proto,
        StorytellerMetadataPrototype metadata,
        float? majorThreatBudget)
    {
        var weight = StationEventComponent.WeightNormal;
        if (proto.TryComp<StationEventComponent>(out var stationEvent, EntityManager.ComponentFactory))
            weight = stationEvent.Weight;

        if (majorThreatBudget is > 0f)
            weight *= Math.Clamp(metadata.ThreatCost / majorThreatBudget.Value, 0.25f, 1f);

        return weight * metadata.WeightModifier * GetRepeatModifier(comp, proto, metadata);
    }

    /// <summary>
    /// Снижает вес недавно случившегося Neutral/MinorCalm и линейно восстанавливает его со временем.
    /// </summary>
    private float GetRepeatModifier(StorytellerRuleComponent comp, EntityPrototype proto, StorytellerMetadataPrototype metadata)
    {
        if (metadata.ThreatType is not (StorytellerThreatType.Neutral or StorytellerThreatType.MinorCalm) ||
            comp.RepeatRecoveryMinutes <= 0f)
            return 1f;

        var lastTime = _eventManager.TimeSinceLastEvent(proto);
        if (lastTime == TimeSpan.Zero)
            return 1f;

        return CalculateRepeatModifier(
            (float) (GameTicker.RoundDuration() - lastTime).TotalMinutes,
            comp.RepeatRecoveryMinutes,
            comp.RepeatMinWeight);
    }

    /// <summary>
    /// Множитель веса повторного события через заданное число минут после прошлого запуска.
    /// </summary>
    public static float CalculateRepeatModifier(float minutesSinceLast, float recoveryMinutes, float minWeight)
    {
        return MathHelper.Lerp(minWeight, 1f, Math.Clamp(minutesSinceLast / recoveryMinutes, 0f, 1f));
    }

    private void TriggerEvent(Entity<StorytellerRuleComponent> entity, EntityPrototype proto, StorytellerMetadataPrototype metadata)
    {
        var comp = entity.Comp;
        switch (metadata.ThreatType)
        {
            case StorytellerThreatType.MajorAntag:
                comp.MajorThreatBudget = MathF.Max(0f, comp.MajorThreatBudget - metadata.ThreatCost);
                if (ProtoMan.TryIndex<StorytellerTypePrototype>(comp.StorytellerType.ToString(), out var typeProto) &&
                    typeProto.MaxMajorBudgetCarryover is { } carryover)
                {
                    comp.MajorThreatBudget = MathF.Min(comp.MajorThreatBudget, carryover);
                }

                comp.LastMajorEventTime = Timing.CurTime;
                break;
            case StorytellerThreatType.MajorCalm:
                comp.MajorCalmPending = false;
                break;
            case StorytellerThreatType.Helpful:
                comp.LastHelpfulEventTime = Timing.CurTime;
                break;
            case StorytellerThreatType.Neutral:
                comp.LastNeutralEventTime = Timing.CurTime;
                break;
            default:
                comp.ThreatBudget = MathF.Max(0f, comp.ThreatBudget - metadata.ThreatCost);
                break;
        }

        var ruleUid = GameTicker.AddGameRule(proto.ID);
        GameTicker.StartGameRule(ruleUid);

        comp.ActiveStorytellerRules.Add(ruleUid);
        comp.EventHistory.Add(proto.ID);

        // Общий кулдаун обновляем и для MajorAntag, чтобы следом сразу не срабатывало обычное событие.
        comp.LastAnyEventTime = Timing.CurTime;

        RecordEventTriggered(proto.ID, metadata);
        LogTelemetryTick(comp, GetStationMetrics(comp), false);
    }

    private void TryLogStarvation(
        StorytellerRuleComponent comp,
        in StationMetricsSnapshot metrics,
        Dictionary<EntityPrototype, StorytellerMetadataPrototype>? eligibleEvents = null)
    {
        if (comp.ThreatBudget <= 80f && comp.MajorThreatBudget <= 80f ||
            Timing.CurTime - _lastStarvationWarningTime <= TimeSpan.FromMinutes(5))
            return;

        _lastStarvationWarningTime = Timing.CurTime;
        LogStarvationDiagnostics(comp, metrics, eligibleEvents);
    }

    private void LogStarvationDiagnostics(
        StorytellerRuleComponent comp,
        in StationMetricsSnapshot metrics,
        Dictionary<EntityPrototype, StorytellerMetadataPrototype>? eligibleEvents)
    {
        _sawmill.Warning($"Storyteller Starvation Diagnostics: Budget={comp.ThreatBudget}, MajorBudget={comp.MajorThreatBudget}, Pacing={comp.PacingState}, Players={metrics.TotalPlayers}, RoundDuration={GameTicker.RoundDuration().TotalMinutes:F1}m");

        if (eligibleEvents is { Count: > 0 })
        {
            _sawmill.Warning($"Found {eligibleEvents.Count} eligible events, calculating weights:");
            foreach (var (proto, metadata) in eligibleEvents)
            {
                var weight = GetEventWeight(comp, proto, metadata, comp.MajorThreatBudget);
                _sawmill.Warning($"  Event: {proto.ID}, Type: {metadata.ThreatType}, FinalWeight: {weight}, Cost: {metadata.ThreatCost}");
            }
        }

        ProtoMan.TryIndex<StorytellerTypePrototype>(comp.StorytellerType.ToString(), out var typeProto);
        var reasons = new Dictionary<StorytellerEventRejection, int>();
        foreach (var metadata in ProtoMan.EnumeratePrototypes<StorytellerMetadataPrototype>())
        {
            if (GetSlot(metadata.ThreatType) != StorytellerEventSlot.MajorAntag || !TryGetEventPrototype(metadata, out var proto))
                continue;

            var rejection = GetRejection(comp, metrics, typeProto, proto, metadata);
            if (rejection != StorytellerEventRejection.None)
                reasons[rejection] = reasons.GetValueOrDefault(rejection) + 1;
        }

        foreach (var (reason, count) in reasons)
        {
            _sawmill.Warning($"  Skipped {count} major events due to: {reason}");
        }
    }

    /// <summary>
    /// Независимые потоки запуска событий.
    /// </summary>
    private enum StorytellerEventSlot : byte
    {
        Regular,
        MajorCalm,
        MajorAntag,
    }

    /// <summary>
    /// Причина, по которой событие сейчас нельзя запустить.
    /// </summary>
    private enum StorytellerEventRejection : byte
    {
        None,
        BlockedByType,
        HelpNotNeeded,
        CategoryCooldown,
        StationTooWeak,
        CrewTooStressed,
        PacingState,
        Budget,
        AlreadyActive,
        NotEnoughPlayers,
        TooEarly,
        MaxOccurrences,
        ReoccurrenceDelay,
        RoundEnd,
    }
}
