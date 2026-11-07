using System.Linq;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server.Antag;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server.RoundEnd;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared.GameTicking.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Station.Components;
using Content.Shared.Warps;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.ClockworkCult.GameRule;

/// <summary>
/// Manages the Ratvar Clockwork Cult game rule: stages, progression, goals, and round-end summary.
/// </summary>
public sealed partial class ClockworkCultRuleSystem : GameRuleSystem<ClockworkCultRuleComponent>
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IChatManager _chatMan = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private AntagSelectionSystem _antagSelection = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private FactionWorkshopSystem _workshop = default!;
    [Dependency] private HeartOfRatvarSystem _heartSystem = default!;
    [Dependency] private ClockworkCultistSystem _cultistSystem = default!;

    private static readonly ProtoId<NpcFactionPrototype> ClockworkFactionId = "ClockworkCult";
    private static readonly ProtoId<NpcFactionPrototype> NanoTrasenFactionId = "NanoTrasen";
    private static readonly ProtoId<SunriseFactionPrototype> ClockworkWorkshopFactionId = "Clockwork";
    private float _updateTimer = 0f;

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
        RecalculateGoals(component);
    }

    protected override void Started(EntityUid uid, ClockworkCultRuleComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);
        RecalculateGoals(component);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _updateTimer += frameTime;
        if (_updateTimer < 1.0f)
            return;

        _updateTimer = 0f;

        var rule = GetRule();
        if (rule == null)
            return;

        CheckStageProgression(rule);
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
        var powerRevealRatio = isLowpop ? rule.LowpopPowerRevealRatio : rule.HighpopPowerRevealRatio;
        var crewRevealRatio = isLowpop ? rule.LowpopCrewRevealRatio : rule.HighpopCrewRevealRatio;

        rule.PowerGoal = 120 + crewCount * powerPerCrew;
        rule.BeaconGoal = Math.Max(3, crewCount / 10);
        rule.CultistsGoal = Math.Max(2, crewCount / 10);
        rule.RevealPowerThreshold = (int)(rule.PowerGoal * powerRevealRatio);
        rule.RevealCrewThreshold = Math.Max(3, (int)(crewCount * crewRevealRatio));

        if (rule.RitualZones.Count < 3)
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
                rule.RitualZones = candidates.DistinctBy(c => c.Name).Take(3).ToList();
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

        CheckReveal(rule, aliveCultists);

        if (rule.Stage == ClockworkCultStage.Asleep && aliveCultists > 0)
        {
            rule.Stage = ClockworkCultStage.DemandsPower;
            NotifyCultists(Loc.GetString("clockwork-stage-demands-power"));
        }

        if (rule.Stage == ClockworkCultStage.DemandsPower)
        {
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

            if (rule.ClockworkPower >= rule.PowerGoal &&
                activeBeacons >= rule.BeaconGoal &&
                aliveCultists >= rule.CultistsGoal)
            {
                rule.Stage = ClockworkCultStage.NeedHeart;

                var powerCost = (int)Math.Round(0.6 * rule.PowerGoal);
                rule.ClockworkPower = Math.Max(0, rule.ClockworkPower - powerCost);
                UpdateAllWorkshopsPower();

                var z1 = rule.RitualZones.Count > 0 ? rule.RitualZones[0].Name : Loc.GetString("clockwork-zone-unknown");
                var z2 = rule.RitualZones.Count > 1 ? rule.RitualZones[1].Name : Loc.GetString("clockwork-zone-unknown");
                var z3 = rule.RitualZones.Count > 2 ? rule.RitualZones[2].Name : Loc.GetString("clockwork-zone-unknown");

                NotifyCultists(Loc.GetString("clockwork-stage-need-heart-zones",
                    ("zone1", z1),
                    ("zone2", z2),
                    ("zone3", z3)));
            }
        }
    }

    public void CheckReveal(ClockworkCultRuleComponent rule, int aliveCultists)
    {
        if (rule.IsRevealed)
            return;

        if (rule.ClockworkPower < rule.RevealPowerThreshold && aliveCultists < rule.RevealCrewThreshold)
            return;

        rule.IsRevealed = true;

        var crewCount = _player.Sessions.Count(s => s.AttachedEntity != null && _mobState.IsAlive(s.AttachedEntity.Value));
        var percent = crewCount > 0 ? (int)Math.Round((double)aliveCultists / crewCount * 100) : 0;
        var announcement = Loc.GetString("clockwork-reveal-announcement", ("percent", percent));

        _chat.DispatchGlobalAnnouncement(
            announcement,
            sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
            playDefault: true,
            colorOverride: Color.Gold);

        var query = EntityQueryEnumerator<ClockworkCultistComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            EnsureComp<ClockworkRevealedComponent>(uid);
        }

        NotifyCultists(Loc.GetString("clockwork-reveal-cultists-notice"));
    }

    public void TrySummonHeartOnAltar(Entity<ClockworkAltarComponent> altar, EntityUid user, ClockworkCultRuleComponent rule)
    {
        _heartSystem.TryStartSummonHeartOnAltar(altar, user);
    }

    public void HandleAltarInteraction(Entity<ClockworkAltarComponent> altar, EntityUid user)
    {
        var rule = GetRule();
        if (rule != null && rule.Stage == ClockworkCultStage.NeedHeart)
        {
            TrySummonHeartOnAltar(altar, user, rule);
        }
    }

    private void AfterEntitySelected(Entity<ClockworkCultRuleComponent> ent, ref AfterAntagEntitySelectedEvent args)
    {
        RecalculateGoals(ent.Comp);

        if (TryComp<ClockworkCultistComponent>(args.EntityUid, out var cultistComp))
        {
            _cultistSystem.GrantClockworkActions(args.EntityUid, cultistComp);
            _faction.AddFaction(args.EntityUid, ClockworkFactionId);
            _faction.RemoveFaction(args.EntityUid, NanoTrasenFactionId);
        }
        else
        {
            _cultistSystem.TryConvertCultist(args.EntityUid, giveConversionItem: false, rule: ent.Comp);
        }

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

        var targetFaction = rule.WorkshopFactionId != default ? rule.WorkshopFactionId : ClockworkWorkshopFactionId;
        if (ev.Faction != targetFaction)
            return;

        ev.UsesPower = true;
        ev.AvailablePower = rule.ClockworkPower;
    }

    private void OnTryConsumeWorkshopPower(ref TryConsumeFactionWorkshopPowerEvent ev)
    {
        var rule = GetRule();
        if (rule == null)
            return;

        var targetFaction = rule.WorkshopFactionId != default ? rule.WorkshopFactionId : ClockworkWorkshopFactionId;
        if (ev.Faction != targetFaction)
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
        var targetFaction = rule != null && rule.WorkshopFactionId != default
            ? rule.WorkshopFactionId
            : ClockworkWorkshopFactionId;

        var query = EntityQueryEnumerator<FactionWorkshopComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Faction == targetFaction)
            {
                _workshop.UpdateUiState((uid, comp));
            }
        }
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
                var remainingCurses = 3;
                if (rule.ActiveHeart != null && TryComp<HeartOfRatvarComponent>(rule.ActiveHeart.Value, out var heart))
                    remainingCurses = heart.TotalCurses;
                report = Loc.GetString("clockwork-study-stage-3", ("remaining", remainingCurses));
                break;
            case ClockworkCultStage.NeedsSummoning:
                report = Loc.GetString("clockwork-study-stage-4");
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
