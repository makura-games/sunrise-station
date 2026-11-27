using System.Linq;
using Content.Server.Antag;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared.GameTicking.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Station.Components;
using Content.Shared.Warps;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.GameRule;

/// <summary>
/// Manages the Ratvar Clockwork Cult game rule: stages, progression, goals, and round-end summary.
/// </summary>
public sealed partial class ClockworkCultRuleSystem : GameRuleSystem<ClockworkCultRuleComponent>
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IChatManager _chatMan = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private AntagSelectionSystem _antagSelection = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private ClockworkCultistSystem _cultistSystem = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkCultRuleComponent, AfterAntagEntitySelectedEvent>(AfterEntitySelected);
        SubscribeLocalEvent<GetFactionWorkshopPowerEvent>(OnGetWorkshopPower);
        SubscribeLocalEvent<TryConsumeFactionWorkshopPowerEvent>(OnTryConsumeWorkshopPower);
        SubscribeLocalEvent<IsRatvarRisenEvent>(OnIsRatvarRisen);
        SubscribeLocalEvent<ClockworkCultistComponent, ClockworkStudyVeilActionEvent>(OnStudyVeilAction);
    }

    protected override void Added(EntityUid uid, ClockworkCultRuleComponent component, GameRuleComponent gameRule, GameRuleAddedEvent args)
    {
        base.Added(uid, component, gameRule, args);
        component.NextUpdateTime = _timing.CurTime + component.UpdateInterval;
        RecalculateGoals(component);
    }

    protected override void Started(EntityUid uid, ClockworkCultRuleComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);
        component.NextUpdateTime = _timing.CurTime + component.UpdateInterval;
        RecalculateGoals(component);
    }

    protected override void ActiveTick(EntityUid uid, ClockworkCultRuleComponent component, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);

        // Отложенные визуалы Reveal проверяем на каждом тике для точного соблюдения паузимого таймера.
        ProcessPendingRevealVisuals(component);

        if (_timing.CurTime < component.NextUpdateTime)
            return;

        component.NextUpdateTime = _timing.CurTime + component.UpdateInterval;
        CheckStageProgression(component);
    }

    public ClockworkCultRuleComponent? GetRule()
    {
        var query = EntityQueryEnumerator<ClockworkCultRuleComponent>();
        while (query.MoveNext(out _, out var rule))
        {
            return rule;
        }
        return null;
    }

    public void RecalculateGoals(ClockworkCultRuleComponent rule)
    {
        var crewCount = _player.Sessions.Count(s => s.AttachedEntity != null && _mobState.IsAlive(s.AttachedEntity.Value));
        crewCount = Math.Max(1, crewCount);

        var isLowpop = crewCount < rule.LowpopThreshold;
        var powerPerCrew = isLowpop ? rule.LowpopPowerPerCrew : rule.HighpopPowerPerCrew;
        var crewRevealRatio = isLowpop ? rule.LowpopCrewRevealRatio : rule.HighpopCrewRevealRatio;

        rule.PowerGoal = rule.BasePowerGoal + crewCount * powerPerCrew;
        rule.BeaconGoal = Math.Max(rule.MinBeaconGoal, crewCount / 10);
        rule.CultistsGoal = Math.Max(rule.MinCultistsGoal, crewCount / 10);
        rule.RevealPowerThreshold = (int)Math.Round(rule.PowerGoal * rule.PowerRevealRatio);
        rule.RevealCrewThreshold = Math.Max(rule.MinRevealCrewThreshold, (int)Math.Round(crewCount * crewRevealRatio));

        if (rule.RitualZones.Count < rule.RitualZonesCount)
        {
            var stationGrids = new HashSet<EntityUid>();
            var stationQuery = EntityQueryEnumerator<StationDataComponent>();
            while (stationQuery.MoveNext(out _, out var stationData))
            {
                foreach (var grid in stationData.Grids)
                {
                    stationGrids.Add(grid);
                }
            }

            var candidates = new List<(string Name, EntityCoordinates Coords)>();
            var warpQuery = EntityQueryEnumerator<WarpPointComponent, TransformComponent>();
            while (warpQuery.MoveNext(out _, out var warp, out var xform))
            {
                if (string.IsNullOrWhiteSpace(warp.Location))
                    continue;

                if (xform.GridUid == null || !stationGrids.Contains(xform.GridUid.Value))
                    continue;

                var locName = Loc.GetString(warp.Location);
                candidates.Add((locName, xform.Coordinates));
            }

            if (candidates.Count > 0)
            {
                _random.Shuffle(candidates);
                rule.RitualZones = candidates.DistinctBy(c => c.Name).Take(rule.RitualZonesCount).ToList();
            }
        }
    }

    public int GetActiveBeaconsCount()
    {
        var count = 0;
        var query = EntityQueryEnumerator<HeraldsBeaconComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.Anchored && !_disguise.IsDisguised(uid))
                count++;
        }
        return count;
    }

    public int GetAliveCultistsCount()
    {
        var count = 0;
        var query = EntityQueryEnumerator<ClockworkCultistComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out _, out var mobState))
        {
            if (HasComp<ClockworkSoulVesselComponent>(uid))
                continue;

            if (_mobState.IsAlive(uid, mobState))
                count++;
        }
        return count;
    }

    public void CheckStageProgression(ClockworkCultRuleComponent rule)
    {
        var aliveCultists = GetAliveCultistsCount();
        var activeBeacons = GetActiveBeaconsCount();

        CheckPowerReveal(rule);
        CheckCrewReveal(rule, aliveCultists);
        ProcessPendingRevealVisuals(rule);

        if (rule.Stage == ClockworkCultStage.Asleep && aliveCultists > 0)
        {
            rule.Stage = ClockworkCultStage.DemandsPower;
            NotifyCultists(Loc.GetString("clockwork-stage-demands-power"));
        }

        if (rule.Stage == ClockworkCultStage.DemandsPower)
        {
            var allGoalsReached = rule.ClockworkPower >= rule.PowerGoal &&
                                  activeBeacons >= rule.BeaconGoal &&
                                  aliveCultists >= rule.CultistsGoal;

            if (allGoalsReached)
            {
                rule.PowerGoalReached = true;
                rule.BeaconGoalReached = true;
                rule.CultistGoalReached = true;
                rule.Stage = ClockworkCultStage.NeedHeart;

                var powerCost = (int)Math.Round(rule.NeedHeartPowerCostRatio * rule.PowerGoal);
                rule.ClockworkPower = Math.Max(0, rule.ClockworkPower - powerCost);
                UpdateAllWorkshopsPower();

                var z1 = rule.RitualZones.Count > 0 ? rule.RitualZones[0].Name : Loc.GetString("clockwork-zone-unknown");
                var z2 = rule.RitualZones.Count > 1 ? rule.RitualZones[1].Name : Loc.GetString("clockwork-zone-unknown");
                var z3 = rule.RitualZones.Count > 2 ? rule.RitualZones[2].Name : Loc.GetString("clockwork-zone-unknown");

                NotifyCultists(Loc.GetString("clockwork-study-stage-2",
                    ("zone1", z1),
                    ("zone2", z2),
                    ("zone3", z3)));
                return;
            }

            if (rule.ClockworkPower >= rule.PowerGoal && !rule.PowerGoalReached)
            {
                rule.PowerGoalReached = true;
                NotifyCultists(Loc.GetString("clockwork-goal-power-reached"));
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
    }

    /// <summary>
    /// Checks and triggers Power Reveal (~67% of power goal): glowing hands for cultists, no CentComm announcement.
    /// </summary>
    public void CheckPowerReveal(ClockworkCultRuleComponent rule)
    {
        if (rule.PowerRevealed || rule.ClockworkPower < rule.RevealPowerThreshold)
            return;

        rule.PowerRevealed = true;
        NotifyCultists(Loc.GetString("clockwork-power-reveal-cultists-notice"));
        PlaySoundToCultists(rule.PowerRevealSound);

        if (rule.RevealVisualDelay <= TimeSpan.Zero)
            ApplyPowerRevealVisuals(rule);
        else
            rule.PowerRevealVisualTime = _timing.CurTime + rule.RevealVisualDelay;
    }

    /// <summary>
    /// Checks and triggers Crew Reveal (crew threshold): CentComm announcement and halo for cultists.
    /// </summary>
    public void CheckCrewReveal(ClockworkCultRuleComponent rule, int aliveCultists, bool force = false)
    {
        if (rule.CrewRevealed || (!force && aliveCultists < rule.RevealCrewThreshold))
            return;

        rule.CrewRevealed = true;

        // Считаем всех живых гуманоидов (включая культистов), чтобы процент не превышал 100%.
        var crewCount = 0;
        var crewQuery = EntityQueryEnumerator<HumanoidProfileComponent, MobStateComponent>();
        while (crewQuery.MoveNext(out var uid, out _, out var mobState))
        {
            if (_mobState.IsAlive(uid, mobState))
                crewCount++;
        }

        crewCount = Math.Max(crewCount, aliveCultists);
        var percent = crewCount > 0
            ? Math.Clamp((int)Math.Round((double)aliveCultists / crewCount * 100), 1, 100)
            : 100;
        var announcement = Loc.GetString("clockwork-reveal-announcement", ("percent", percent));

        _chat.DispatchGlobalAnnouncement(
            announcement,
            sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
            playDefault: true,
            colorOverride: Color.Gold);

        NotifyCultists(Loc.GetString("clockwork-crew-reveal-cultists-notice"));
        PlaySoundToCultists(rule.CrewRevealSound);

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

    private void PlaySoundToCultists(SoundSpecifier? sound)
    {
        if (sound == null)
            return;

        var cultistQuery = EntityQueryEnumerator<ClockworkCultistComponent, ActorComponent>();
        while (cultistQuery.MoveNext(out var uid, out _, out var actor))
        {
            _audio.PlayEntity(sound, Filter.SinglePlayer(actor.PlayerSession), uid, false);
        }
    }

    private void AfterEntitySelected(Entity<ClockworkCultRuleComponent> ent, ref AfterAntagEntitySelectedEvent args)
    {
        RecalculateGoals(ent.Comp);

        // Если ClockworkCultistComponent уже навешан из прототипа, OnCultistStartup сам выдал фракции и экшены.
        if (!HasComp<ClockworkCultistComponent>(args.EntityUid))
            _cultistSystem.TryConvertCultist(args.EntityUid, giveConversionItem: false, rule: ent.Comp);

        CheckStageProgression(ent.Comp);
    }

    public void AdjustClockworkPower(int delta, ClockworkCultRuleComponent? rule = null)
    {
        rule ??= GetRule();
        if (rule == null)
            return;

        rule.ClockworkPower = Math.Max(0, rule.ClockworkPower + delta);

        CheckStageProgression(rule);
        UpdateAllWorkshopsPower();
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

    public void UpdateAllWorkshopsPower()
    {
        var rule = GetRule();
        if (rule == null)
            return;

        var ev = new ClockworkPowerChangedEvent(rule.ClockworkPower);
        RaiseLocalEvent(ref ev);
    }

    public void NotifyCultists(string message)
    {
        var cultistQuery = EntityQueryEnumerator<ClockworkCultistComponent, ActorComponent>();
        while (cultistQuery.MoveNext(out _, out _, out var actor))
        {
            _chatMan.ChatMessageToOne(
                Content.Shared.Chat.ChatChannel.Emotes,
                message,
                message,
                EntityUid.Invalid,
                false,
                actor.PlayerSession.Channel);
        }
    }

    private void OnStudyVeilAction(EntityUid uid, ClockworkCultistComponent comp, ClockworkStudyVeilActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;

        if (!TryComp<ActorComponent>(args.Performer, out var actor))
            return;

        var rule = GetRule();
        if (rule == null)
            return;

        string report;
        switch (rule.Stage)
        {
            case ClockworkCultStage.DemandsPower:
                var activeBeacons = GetActiveBeaconsCount();
                var aliveCultists = GetAliveCultistsCount();
                report = Loc.GetString("clockwork-study-stage-1",
                    ("power", rule.ClockworkPower),
                    ("powerGoal", rule.PowerGoal),
                    ("beacons", activeBeacons),
                    ("beaconGoal", rule.BeaconGoal),
                    ("cultists", aliveCultists),
                    ("cultistsGoal", rule.CultistsGoal));
                break;
            case ClockworkCultStage.NeedHeart:
                var z1 = rule.RitualZones.Count > 0 ? rule.RitualZones[0].Name : Loc.GetString("clockwork-zone-unknown");
                var z2 = rule.RitualZones.Count > 1 ? rule.RitualZones[1].Name : Loc.GetString("clockwork-zone-unknown");
                var z3 = rule.RitualZones.Count > 2 ? rule.RitualZones[2].Name : Loc.GetString("clockwork-zone-unknown");
                report = Loc.GetString("clockwork-study-stage-2",
                    ("zone1", z1),
                    ("zone2", z2),
                    ("zone3", z3));
                break;
            case ClockworkCultStage.BreakSeals:
                var remainingCurses = rule.RemainingSeals;
                if (rule.ActiveHeart != null && TryComp<HeartOfRatvarComponent>(rule.ActiveHeart.Value, out var heart))
                    remainingCurses = heart.TotalCurses;
                report = Loc.GetString("clockwork-study-stage-3", ("remaining", remainingCurses));
                break;
            case ClockworkCultStage.NeedsSummoning:
                var arkQuery = EntityQueryEnumerator<ArkOfClockworkJusticarComponent>();
                report = Loc.GetString(arkQuery.MoveNext(out _, out _)
                    ? "clockwork-summoning-ritual-begun"
                    : "clockwork-study-stage-4");
                break;
            case ClockworkCultStage.HasRisen:
                report = Loc.GetString("clockwork-study-stage-5");
                break;
            case ClockworkCultStage.HasFallen:
                report = Loc.GetString("clockwork-study-stage-fallen");
                break;
            default:
                report = Loc.GetString("clockwork-study-stage-asleep");
                break;
        }

        _chatMan.ChatMessageToOne(
            Content.Shared.Chat.ChatChannel.Emotes,
            report,
            report,
            EntityUid.Invalid,
            false,
            actor.PlayerSession.Channel);
    }

    protected override void AppendRoundEndText(
        EntityUid uid,
        ClockworkCultRuleComponent component,
        GameRuleComponent gameRule,
        ref RoundEndTextAppendEvent args)
    {
        switch (component.Stage)
        {
            case ClockworkCultStage.HasRisen:
                args.AddLine(Loc.GetString("clockwork-round-end-victory"));
                break;
            case ClockworkCultStage.HasFallen:
                args.AddLine(Loc.GetString("clockwork-round-end-defeat"));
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
