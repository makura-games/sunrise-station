using Content.Server._Sunrise.Maps;
using System.Linq;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server._Sunrise.ClockworkCult.Objectives;
using Content.Server._Sunrise.StationMetrics;
using Content.Server.Antag;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared.GameTicking.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Warps;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.GameRule;

/// <summary>
/// Управляет игровым правилом Заводного культа Ратвара: стадиями, целями, раскрытием культа и итогами раунда.
/// </summary>
public sealed partial class ClockworkCultRuleSystem : GameRuleSystem<ClockworkCultRuleComponent>
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IChatManager _chatMan = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private AntagSelectionSystem _antagSelection = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ClockworkConstructionPolicySystem _beaconPolicy = default!;
    [Dependency] private ClockworkObjectiveSystem _objectives = default!;
    [Dependency] private ClockworkCultistSystem _cultistSystem = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private GridPlacementSystem _placement = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<HumanoidProfileComponent> _humanoidQuery = default!;
    [Dependency] private EntityQuery<ClockworkMarauderComponent> _marauderQuery = default!;
    [Dependency] private EntityQuery<ClockworkSoulVesselComponent> _vesselQuery = default!;
    [Dependency] private EntityQuery<BorgChassisComponent> _borgQuery = default!;
    [Dependency] private EntityQuery<StationAiHeldComponent> _stationAiHeldQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<ClockworkCultRuleComponent, AfterAntagEntitySelectedEvent>(AfterEntitySelected);
        SubscribeLocalEvent<GetFactionWorkshopPowerEvent>(OnGetWorkshopPower);
        SubscribeLocalEvent<TryConsumeFactionWorkshopPowerEvent>(OnTryConsumeWorkshopPower);
        SubscribeLocalEvent<RefundFactionWorkshopPowerEvent>(OnRefundWorkshopPower);
        SubscribeLocalEvent<IsRatvarRisenEvent>(OnIsRatvarRisen);
        SubscribeLocalEvent<ClockworkCultistComponent, ClockworkStudyVeilActionEvent>(OnStudyVeilAction);
        SubscribeLocalEvent<CheckAntagLoudEvent>(OnCheckAntagLoud);
    }

    protected override void Started(EntityUid uid, ClockworkCultRuleComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);
        component.NextUpdateTime = _timing.CurTime + component.UpdateInterval;
        FillRitualZones(component);
        if (GameTicker.RunLevel == GameRunLevel.InRound)
            InitializeGoals(component);
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        if (args.New != GameRunLevel.InRound)
            return;

        var query = EntityQueryEnumerator<ClockworkCultRuleComponent, ActiveGameRuleComponent>();
        while (query.MoveNext(out _, out var rule, out _))
        {
            InitializeGoals(rule);
        }
    }

    /// <summary>На старте раунда ждём появления всего экипажа. Поздний запуск правила использует текущий состав.</summary>
    public void InitializeGoals(ClockworkCultRuleComponent rule)
    {
        if (rule.GoalsInitialized)
            return;

        rule.GoalsInitialized = true;
        rule.RefreshGoalsAt = _timing.CurTime + TimeSpan.FromMinutes(2);
        RecalculateGoals(rule);
        CheckStageProgression(rule);
    }

    protected override void Ended(EntityUid uid, ClockworkCultRuleComponent component, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        base.Ended(uid, component, gameRule, args);
        RaiseLocalEvent(new ClockworkCultRuleEndedEvent(component));
    }

    protected override void ActiveTick(EntityUid uid, ClockworkCultRuleComponent component, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);

        // Отложенные визуалы Reveal проверяем на каждом тике для точного соблюдения паузимого таймера.
        ProcessPendingRevealVisuals(component);
        if (component.PendingRevealSound is { } pendingSound)
            PlayRevealSound(component, pendingSound);

        if (component is { GoalsInitialized: true, GoalsRefreshed: false } && _timing.CurTime >= component.RefreshGoalsAt)
        {
            component.GoalsRefreshed = true;
            RecalculateGoals(component);
        }
        else if (_timing.CurTime < component.NextUpdateTime)
            return;

        component.NextUpdateTime = _timing.CurTime + component.UpdateInterval;
        RefreshRitualZones(component);
        CheckStageProgression(component);
    }

    public ClockworkCultRuleComponent? GetRule() => GetRitualRule();

    /// <summary>Находит активное правило по его Ковчегу или Ратвару, не подменяя их сущностями другого ритуала.</summary>
    public ClockworkCultRuleComponent? GetRitualRule(EntityUid? ark = null, EntityUid? ratvar = null)
        => GetRuleEntity(ark, ratvar)?.Comp;

    public Entity<ClockworkCultRuleComponent>? GetRuleEntity(EntityUid? ark = null, EntityUid? ratvar = null,
        ClockworkCultRuleComponent? expected = null)
    {
        var query = EntityQueryEnumerator<ClockworkCultRuleComponent, ActiveGameRuleComponent>();
        while (query.MoveNext(out var uid, out var rule, out _))
        {
            if (!TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid) &&
                (ark == null || rule.ActiveArk == ark) && (ratvar == null || rule.ActiveRatvar == ratvar) &&
                (expected == null || rule == expected))
                return (uid, rule);
        }
        return null;
    }

    public void RecalculateGoals(ClockworkCultRuleComponent rule)
    {
        var crewCount = CountCrew().Total;
        var powerPerCrew = crewCount < rule.LowpopThreshold ? rule.LowpopPowerPerCrew : rule.HighpopPowerPerCrew;

        if (!rule.PowerGoalReached)
            rule.PowerGoal = rule.BasePowerGoal + crewCount * powerPerCrew;
        if (!rule.BeaconGoalReached)
            rule.BeaconGoal = Math.Max(rule.MinBeaconGoal, crewCount / Math.Max(1, rule.CrewPerBeaconGoal));
        if (!rule.CultistGoalReached)
            rule.CultistsGoal = Math.Max(rule.MinCultistsGoal, crewCount / Math.Max(1, rule.CrewPerCultistGoal));
        if (!rule.PowerRevealed)
            rule.RevealPowerThreshold = (int)Math.Round(rule.PowerGoal * rule.PowerRevealRatio);
        UpdateCrewRevealThreshold(rule, crewCount);
        FillRitualZones(rule);
    }

    private static void UpdateCrewRevealThreshold(ClockworkCultRuleComponent rule, int crewCount)
    {
        if (rule.CrewRevealed)
            return;

        var ratio = crewCount < rule.LowpopThreshold ? rule.LowpopCrewRevealRatio : rule.HighpopCrewRevealRatio;
        rule.RevealCrewThreshold = Math.Max(rule.MinRevealCrewThreshold, (int)Math.Round(crewCount * ratio));
    }

    private void FillRitualZones(ClockworkCultRuleComponent rule)
    {
        if (rule.RitualZones.Count >= rule.RitualZonesCount)
            return;

        foreach (var candidate in GetRitualZoneCandidates(rule))
        {
            if (rule.RitualZones.Count >= rule.RitualZonesCount)
                break;
            if (rule.RitualZones.All(z => z.Name != candidate.Name))
                rule.RitualZones.Add(candidate);
        }
    }

    /// <summary>
    /// Проверяет, пригодна ли точка WarpPoint на гриде станции для ритуальной зоны или спавна деталей
    /// (исключает маяки в космосе, на решётках и на узких внешних мостиках).
    /// </summary>
    public bool IsValidStationRitualPoint(
        WarpPointComponent warp,
        TransformComponent xform,
        HashSet<EntityUid> stationGrids,
        out bool hasSafeAtmosphere)
    {
        hasSafeAtmosphere = false;

        if (warp.Follow || string.IsNullOrWhiteSpace(warp.Location))
            return false;

        if (xform.GridUid is not { } gridUid || !stationGrids.Contains(gridUid))
            return false;

        if (!_gridQuery.TryGetComponent(gridUid, out var grid))
            return false;

        var centerTile = _maps.CoordinatesToTile(gridUid, grid, xform.Coordinates);
        if (_placement.IsEmptyOrSpaceTile(gridUid, grid, centerTile))
            return false;

        if (!_placement.TryFindFloorArea(gridUid, grid, centerTile, 2, 1, out _))
            return false;

        if (_atmosphere.HasAtmosphere(gridUid))
        {
            ReadOnlySpan<Vector2i> checkOffsets =
            [
                Vector2i.Zero,
                new Vector2i(1, 0),
                new Vector2i(-1, 0),
                new Vector2i(0, 1),
                new Vector2i(0, -1),
            ];

            foreach (var offset in checkOffsets)
            {
                var checkTile = centerTile + offset;
                if (_placement.IsEmptyOrSpaceTile(gridUid, grid, checkTile))
                    continue;

                var mixture = _atmosphere.GetTileMixture(gridUid, xform.MapUid, checkTile);
                if (mixture != null && mixture.Pressure >= (GetRule()?.MinimumRitualPressure ?? ClockworkCultRuleComponent.DefaultMinimumRitualPressure))
                {
                    hasSafeAtmosphere = true;
                    break;
                }
            }
        }

        return true;
    }

    public int GetActiveBeaconsCount()
    {
        var count = 0;
        var query = EntityQueryEnumerator<HeraldsBeaconComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _))
        {
            if (_beaconPolicy.IsActiveBeacon(uid))
                count++;
        }
        return count;
    }

    public int GetAliveCultistsCount()
    {
        return CountCrew().Cultists;
    }

    /// <summary>Разум учитывается один раз по собственному телу, даже если игрок временно отключён или наблюдает.</summary>
    public ClockworkCrewCount CountCrew()
    {
        var total = 0;
        var cultists = 0;
        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out _, out var mind))
        {
            if (mind.OwnedEntity is not { } body || TerminatingOrDeleted(body) || EntityManager.IsQueuedForDeletion(body) ||
                !(_humanoidQuery.HasComp(body) || _marauderQuery.HasComp(body)) ||
                _vesselQuery.HasComp(body) || _borgQuery.HasComp(body) ||
                _stationAiHeldQuery.HasComp(body) || _scarabQuery.HasComp(body) ||
                !_mobStateQuery.TryComp(body, out var state) || !_mobState.IsAlive(body, state))
                continue;

            total++;
            if (_cultistQuery.HasComp(body))
                cultists++;
        }

        return new ClockworkCrewCount(total, cultists);
    }

    /// <summary>Возвращает состояние целей для отчёта Завесы и личного списка игрока.</summary>
    public ClockworkObjectiveSnapshot GetObjectiveSnapshot(ClockworkCultRuleComponent rule)
    {
        var seals = rule.RemainingSeals;
        if (TryComp<HeartOfRatvarComponent>(rule.ActiveHeart, out var heart))
            seals = heart.TotalCurses;

        return new ClockworkObjectiveSnapshot(
            rule.ClockworkPower, rule.PowerGoal, rule.PowerGoalReached,
            GetAliveCultistsCount(), rule.CultistsGoal, rule.CultistGoalReached,
            GetActiveBeaconsCount(), rule.BeaconGoal, rule.BeaconGoalReached,
            seals, ClockworkParts.Types.Count, rule.Stage);
    }

    public void CheckStageProgression(ClockworkCultRuleComponent rule)
    {
        if (!rule.GoalsInitialized)
            return;

        var crew = CountCrew();
        var aliveCultists = crew.Cultists;
        var activeBeacons = GetActiveBeaconsCount();

        // Фиксируем платёж до любых уведомлений. Раскрытие проверяем по сумме до списания.
        var power = rule.ClockworkPower;
        int? payment = null;
        if (rule.Stage is ClockworkCultStage.Asleep or ClockworkCultStage.DemandsPower &&
            !rule.PowerGoalReached && power >= rule.PowerGoal)
        {
            rule.PowerGoalReached = true;
            payment = Math.Clamp((int)Math.Round(rule.NeedHeartPowerCostRatio * rule.PowerGoal), 0, power);
            rule.ClockworkPower -= payment.Value;
        }

        CheckPowerReveal(rule, power);
        CheckCrewReveal(rule, crew);
        ProcessPendingRevealVisuals(rule);

        if (rule.Stage == ClockworkCultStage.Asleep && aliveCultists > 0)
        {
            rule.Stage = ClockworkCultStage.DemandsPower;
            NotifyCultists(Loc.GetString("clockwork-stage-demands-power"));
        }

        if (payment is { } cost)
        {
            UpdateAllWorkshopsPower(rule);
            NotifyCultists(Loc.GetString("clockwork-goal-power-reached", ("cost", cost)));
        }

        if (rule.Stage != ClockworkCultStage.DemandsPower)
            return;

        if (rule.PowerGoalReached &&
            (rule.BeaconGoalReached || activeBeacons >= rule.BeaconGoal) &&
            (rule.CultistGoalReached || aliveCultists >= rule.CultistsGoal))
        {
            rule.BeaconGoalReached = true;
            rule.CultistGoalReached = true;
            rule.Stage = ClockworkCultStage.NeedHeart;

            NotifyCultists(GetStudyVeilReport(rule));
            return;
        }

        if (activeBeacons >= rule.BeaconGoal && !rule.BeaconGoalReached)
        {
            rule.BeaconGoalReached = true;
            NotifyCultists(Loc.GetString("clockwork-goal-beacons-reached"));
        }

        if (aliveCultists >= rule.CultistsGoal && !rule.CultistGoalReached)
        {
            rule.CultistGoalReached = true;
            NotifyCultists(Loc.GetString("clockwork-goal-cultists-reached"));
        }
    }

    /// <summary>
    /// Проверяет и активирует Power Reveal (свечение рук у культистов без объявления ЦК).
    /// </summary>
    private void CheckPowerReveal(ClockworkCultRuleComponent rule, int power)
    {
        if (rule.PowerRevealed || power < rule.RevealPowerThreshold)
            return;

        rule.PowerRevealed = true;
        var cultists = EntityQueryEnumerator<ClockworkCultistComponent>();
        while (cultists.MoveNext(out var uid, out _))
            _cultistSystem.SetBorgGoldEyes(uid, true);

        NotifyCultists(Loc.GetString("clockwork-power-reveal-cultists-notice"));
        PlayRevealSound(rule, rule.PowerRevealSound);

        if (rule.RevealVisualDelay <= TimeSpan.Zero)
            ApplyPowerRevealVisuals(rule);
        else
            rule.PowerRevealVisualTime = _timing.CurTime + rule.RevealVisualDelay;
    }

    /// <summary>
    /// Проверяет и активирует Crew Reveal (объявление ЦК и нимб для культистов).
    /// </summary>
    public void ForceCrewReveal(ClockworkCultRuleComponent rule)
    {
        CheckCrewReveal(rule, CountCrew(), force: true);
    }

    private void CheckCrewReveal(ClockworkCultRuleComponent rule, ClockworkCrewCount crew, bool force = false)
    {
        if (rule.CrewRevealed)
            return;

        UpdateCrewRevealThreshold(rule, crew.Total);
        if (!force && crew.Cultists < rule.RevealCrewThreshold)
            return;

        rule.CrewRevealed = true;
        var announcement = Loc.GetString("clockwork-reveal-announcement", ("percent", crew.CultistPercent));

        _chat.DispatchGlobalAnnouncement(
            announcement,
            sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
            playDefault: true,
            colorOverride: Color.Gold);

        NotifyCultists(Loc.GetString("clockwork-crew-reveal-cultists-notice"));
        PlayRevealSound(rule, rule.CrewRevealSound);

        if (rule.RevealVisualDelay <= TimeSpan.Zero)
            ApplyCrewRevealVisuals(rule);
        else
            rule.CrewRevealVisualTime = _timing.CurTime + rule.RevealVisualDelay;
    }

    private void ProcessPendingRevealVisuals(ClockworkCultRuleComponent rule)
    {
        if (!rule.PowerVisualApplied && rule.PowerRevealVisualTime != null && _timing.CurTime >= rule.PowerRevealVisualTime.Value)
            ApplyPowerRevealVisuals(rule);

        if (!rule.CrewVisualApplied && rule.CrewRevealVisualTime != null && _timing.CurTime >= rule.CrewRevealVisualTime.Value)
            ApplyCrewRevealVisuals(rule);
    }

    private void ApplyPowerRevealVisuals(ClockworkCultRuleComponent rule)
    {
        rule.PowerVisualApplied = true;
        rule.PowerRevealVisualTime = null;

        var query = EntityQueryEnumerator<ClockworkCultistComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            var revealed = EnsureComp<ClockworkRevealedComponent>(uid);
            revealed.PowerRevealed = true;
            Dirty(uid, revealed);
        }
    }

    private void ApplyCrewRevealVisuals(ClockworkCultRuleComponent rule)
    {
        rule.CrewVisualApplied = true;
        rule.CrewRevealVisualTime = null;

        var query = EntityQueryEnumerator<ClockworkCultistComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            var revealed = EnsureComp<ClockworkRevealedComponent>(uid);
            revealed.CrewRevealed = true;
            Dirty(uid, revealed);
        }
    }

    private void PlayRevealSound(ClockworkCultRuleComponent rule, SoundSpecifier? sound)
    {
        if (sound == null)
            return;

        // Сигналы двух порогов должны звучать по очереди, даже если пороги достигнуты в одном тике.
        if (rule.RevealAudioStream is { } stream && !TerminatingOrDeleted(stream) && !EntityManager.IsQueuedForDeletion(stream))
        {
            rule.PendingRevealSound = sound;
            return;
        }

        rule.PendingRevealSound = null;
        var filter = Filter.Empty();
        var cultistQuery = EntityQueryEnumerator<ClockworkCultistComponent, ActorComponent>();
        while (cultistQuery.MoveNext(out _, out _, out var actor))
            filter.AddPlayer(actor.PlayerSession);

        if (filter.Count > 0)
            rule.RevealAudioStream = _audio.PlayGlobal(sound, filter, false)?.Entity;
    }

    private void AfterEntitySelected(Entity<ClockworkCultRuleComponent> ent, ref AfterAntagEntitySelectedEvent args)
    {
        if (_minds.TryGetMind(args.EntityUid, out var mind, out _))
            ent.Comp.CountedMinds.Add(mind);

        // Если ClockworkCultistComponent уже навешан из прототипа, OnCultistStartup сам выдал фракции и экшены.
        if (!HasComp<ClockworkCultistComponent>(args.EntityUid))
            _cultistSystem.TryConvertCultist(args.EntityUid, giveConversionItem: false, rule: ent.Comp);

        _objectives.Bind(args.EntityUid, ent.Owner);
        CheckStageProgression(ent.Comp);
    }

    public void AdjustClockworkPower(int delta, ClockworkCultRuleComponent? rule = null)
    {
        rule ??= GetRule();
        if (rule == null)
            return;

        var wasPaid = rule.PowerGoalReached;
        rule.ClockworkPower = Math.Max(0, rule.ClockworkPower + delta);
        CheckStageProgression(rule);
        if (wasPaid == rule.PowerGoalReached)
            UpdateAllWorkshopsPower(rule);
    }

    private void OnGetWorkshopPower(ref GetFactionWorkshopPowerEvent ev)
    {
        var rule = GetRule();
        if (rule == null)
            return;

        if (ev.Faction != rule.WorkshopFactionId)
            return;

        ev.UsesPower = true;
        ev.AvailablePower = rule.ClockworkPower;
    }

    private void OnRefundWorkshopPower(ref RefundFactionWorkshopPowerEvent ev)
    {
        var rule = GetRule();
        if (rule != null && ev.Faction == rule.WorkshopFactionId && ev.Amount > 0)
            AdjustClockworkPower(ev.Amount, rule);
    }

    private void OnTryConsumeWorkshopPower(ref TryConsumeFactionWorkshopPowerEvent ev)
    {
        var rule = GetRule();
        if (rule == null)
            return;

        if (ev.Faction != rule.WorkshopFactionId)
            return;

        if (rule.ClockworkPower < ev.Cost)
        {
            ev.Success = false;
            return;
        }

        AdjustClockworkPower(-ev.Cost, rule);
        ev.Success = true;
    }

    private void OnIsRatvarRisen(ref IsRatvarRisenEvent args)
    {
        var rule = GetRule();
        if (rule?.HasRisen == true)
            args.HasRisen = true;
    }

    private void OnCheckAntagLoud(ref CheckAntagLoudEvent args)
    {
        if (args.IsLoud || !_cultistQuery.HasComp(args.Entity))
            return;

        var rule = GetRule();
        if (rule is { IsRevealed: true } or { HasRisen: true })
            args.IsLoud = true;
    }

    private void UpdateAllWorkshopsPower(ClockworkCultRuleComponent rule)
    {
        var ev = new ClockworkPowerChangedEvent(rule.ClockworkPower);
        RaiseLocalEvent(ref ev);
    }

    public void NotifyCultists(string message)
    {
        var wrapped = ClockworkCultistSystem.FormatCultChatMessage(message);
        var cultistQuery = EntityQueryEnumerator<ClockworkCultistComponent, ActorComponent>();
        while (cultistQuery.MoveNext(out _, out _, out var actor))
        {
            _chatMan.ChatMessageToOne(
                Content.Shared.Chat.ChatChannel.Emotes,
                message,
                wrapped,
                EntityUid.Invalid,
                false,
                actor.PlayerSession.Channel,
                colorOverride: Color.Gold);
        }
    }

    private void OnStudyVeilAction(EntityUid uid, ClockworkCultistComponent comp, ClockworkStudyVeilActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        if (!TryComp<ActorComponent>(args.Performer, out var actor))
            return;

        if (!TryComp<ClockworkCultRuleComponent>(comp.ObjectiveRule, out var rule))
            return;

        var report = GetStudyVeilReport(rule);

        _chatMan.ChatMessageToOne(
            Content.Shared.Chat.ChatChannel.Emotes,
            report,
            ClockworkCultistSystem.FormatCultChatMessage(report),
            EntityUid.Invalid,
            false,
            actor.PlayerSession.Channel,
            colorOverride: Color.Gold);
    }

    /// <summary>
    /// Формирует текст отчёта способности «Изучить Завесу» для текущей стадии культа.
    /// </summary>
    public string GetStudyVeilReport(ClockworkCultRuleComponent rule)
    {
        switch (rule.Stage)
        {
            case ClockworkCultStage.DemandsPower:
                var snapshot = GetObjectiveSnapshot(rule);
                return Loc.GetString("clockwork-study-stage-1",
                    ("power", snapshot.Power),
                    ("powerGoal", snapshot.PowerGoal),
                    ("beacons", snapshot.Beacons),
                    ("beaconGoal", rule.BeaconGoal),
                    ("cultists", snapshot.Cultists),
                    ("cultistsGoal", rule.CultistsGoal));

            case ClockworkCultStage.NeedHeart:
                var zones = rule.RitualZones.Where(z => IsRitualZoneAvailable(z.Coords, rule))
                    .Select(z => z.Name).Take(3).ToArray();
                if (zones.Length == 0)
                    return Loc.GetString("clockwork-pinpointer-no-ritual-zones");

                var unknown = Loc.GetString("clockwork-zone-unknown");
                return Loc.GetString("clockwork-study-stage-2",
                    ("zone1", zones[0]),
                    ("zone2", zones.ElementAtOrDefault(1) ?? unknown),
                    ("zone3", zones.ElementAtOrDefault(2) ?? unknown));

            case ClockworkCultStage.BreakSeals:
                var seals = GetObjectiveSnapshot(rule);
                return Loc.GetString("clockwork-study-stage-3", ("remaining", seals.RemainingSeals), ("target", seals.TotalSeals));

            case ClockworkCultStage.NeedsSummoning:
                return Loc.GetString("clockwork-study-stage-4");

            case ClockworkCultStage.SummoningArk:
                return Loc.GetString("clockwork-study-stage-ark");

            case ClockworkCultStage.HasRisen:
                return Loc.GetString(rule.VictorySecured ? "clockwork-study-wave" : "clockwork-study-stage-5");

            case ClockworkCultStage.HasFallen:
                return Loc.GetString("clockwork-study-stage-fallen");

            default:
                return Loc.GetString("clockwork-study-stage-asleep");
        }
    }

    protected override void AppendRoundEndText(
        EntityUid uid,
        ClockworkCultRuleComponent component,
        GameRuleComponent gameRule,
        ref RoundEndTextAppendEvent args)
    {
        switch (component.Stage)
        {
            case ClockworkCultStage.HasRisen when component.VictorySecured:
                args.AddLine(Loc.GetString("clockwork-round-end-victory"));
                break;
            case ClockworkCultStage.HasFallen:
                args.AddLine(Loc.GetString("clockwork-round-end-draw"));
                break;
            default:
                args.AddLine(Loc.GetString("clockwork-round-end-halted", ("stage", component.Stage.ToString())));
                break;
        }

        args.AddLine(Loc.GetString("clockwork-round-end-power-summary", ("power", component.ClockworkPower), ("goal", component.PowerGoal)));
        args.AddLine(Loc.GetString("clockwork-round-end-cultists-header"));

        var antags = _antagSelection.GetAntagIdentifiers(uid);
        foreach (var (_, sessionData, name) in antags)
        {
            args.AddLine(Loc.GetString("clockwork-round-end-cultist-entry", ("name", name), ("user", sessionData.UserName)));
        }
    }
}

/// <summary>
/// Уведомляет исполнителя ритуала после штатной остановки игрового правила.
/// </summary>
public sealed record ClockworkCultRuleEndedEvent(ClockworkCultRuleComponent Rule);
