using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.GameTicking.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Objectives.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.Objectives;

/// <summary>Привязывает личные цели культиста к его игровому правилу.</summary>
public sealed partial class ClockworkObjectiveSystem : EntitySystem
{
    [Dependency] private ClockworkCultRuleSystem _rules = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private EntityQuery<ClockworkObjectiveConditionComponent> _objectiveQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultRuleComponent> _ruleQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;

    private static readonly EntProtoId[] Objectives =
    [
        "SunriseClockworkPowerObjective",
        "SunriseClockworkCultistsObjective",
        "SunriseClockworkBeaconsObjective",
        "SunriseClockworkHeartObjective",
        "SunriseClockworkSealsObjective",
        "SunriseClockworkRatvarObjective",
    ];

    public override void Initialize()
    {
        SubscribeLocalEvent<ClockworkCultistComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<ClockworkObjectiveConditionComponent, ObjectiveAssignedEvent>(OnAssigned);
        SubscribeLocalEvent<ClockworkObjectiveConditionComponent, ObjectiveGetProgressEvent>(OnGetProgress);
    }

    private void OnMindAdded(Entity<ClockworkCultistComponent> ent, ref MindAddedMessage args)
    {
        Assign(ent.Owner, args.Mind);
    }

    /// <summary>Привязывает тело к правилу и выдаёт комплект текущему разуму, если он уже в теле.</summary>
    public void Bind(EntityUid body, EntityUid? rule = null)
    {
        if (!_cultistQuery.TryComp(body, out var cultist))
            return;

        if (rule != null)
            cultist.ObjectiveRule = rule;

        if (_minds.TryGetMind(body, out var mindId, out var mind))
            Assign(body, (mindId, mind));
    }

    private void Assign(EntityUid body, Entity<MindComponent> mind)
    {
        if (!_cultistQuery.TryComp(body, out var cultist))
            return;

        var rule = cultist.ObjectiveRule;
        if (rule == null)
        {
            foreach (var objective in mind.Comp.Objectives)
            {
                if (_objectiveQuery.TryComp(objective, out var condition))
                {
                    rule = condition.Rule;
                    break;
                }
            }

            rule ??= GetUnambiguousRule();
        }

        if (!_ruleQuery.HasComp(rule))
            return;

        cultist.ObjectiveRule = rule;
        var assigned = new HashSet<string>();
        foreach (var objective in mind.Comp.Objectives)
        {
            if (!_objectiveQuery.TryComp(objective, out var condition))
                continue;

            condition.Rule = rule;
            if (MetaData(objective).EntityPrototype is { } prototype)
                assigned.Add(prototype.ID);
        }

        foreach (var prototype in Objectives)
        {
            if (!assigned.Contains(prototype.Id))
                _minds.TryAddObjective(mind, mind.Comp, prototype.Id);
        }
    }

    private EntityUid? GetUnambiguousRule()
    {
        EntityUid? rule = null;
        var query = EntityQueryEnumerator<ClockworkCultRuleComponent, ActiveGameRuleComponent>();
        while (query.MoveNext(out var uid, out _, out _))
        {
            if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                continue;

            if (rule != null)
                return null;

            rule = uid;
        }

        return rule;
    }

    /// <summary>Удаляет цели Заводного культа из разума при деконверсии.</summary>
    public void Remove(Entity<MindComponent> mind)
    {
        for (var i = mind.Comp.Objectives.Count - 1; i >= 0; i--)
        {
            if (_objectiveQuery.HasComp(mind.Comp.Objectives[i]))
                _minds.TryRemoveObjective(mind, mind.Comp, i);
        }
    }

    private void OnAssigned(Entity<ClockworkObjectiveConditionComponent> ent, ref ObjectiveAssignedEvent args)
    {
        if (!_cultistQuery.TryComp(args.Mind.OwnedEntity, out var cultist) || !_ruleQuery.HasComp(cultist.ObjectiveRule))
        {
            args.Cancelled = true;
            return;
        }

        ent.Comp.Rule = cultist.ObjectiveRule;
    }

    private void OnGetProgress(Entity<ClockworkObjectiveConditionComponent> ent, ref ObjectiveGetProgressEvent args)
    {
        if (!_ruleQuery.TryComp(ent.Comp.Rule, out var rule))
        {
            args.Progress = 0f;
            return;
        }

        var snapshot = _rules.GetObjectiveSnapshot(rule);
        var (current, target, completed) = ent.Comp.Kind switch
        {
            ClockworkObjectiveKind.Power => (snapshot.Power, snapshot.PowerGoal, snapshot.PowerReached),
            ClockworkObjectiveKind.Cultists => (snapshot.Cultists, snapshot.CultistsGoal, snapshot.CultistsReached),
            ClockworkObjectiveKind.Beacons => (snapshot.Beacons, snapshot.BeaconGoal, snapshot.BeaconsReached),
            ClockworkObjectiveKind.Heart => (0, 1, snapshot.Stage >= ClockworkCultStage.BreakSeals),
            ClockworkObjectiveKind.Seals => (snapshot.TotalSeals - snapshot.RemainingSeals, snapshot.TotalSeals,
                snapshot.Stage >= ClockworkCultStage.NeedsSummoning),
            _ => (0, 1, snapshot.Stage == ClockworkCultStage.HasRisen),
        };

        args.Progress = completed || target <= 0 ? 1f : Math.Clamp((float) current / target, 0f, 1f);
        var displayedCurrent = completed ? Math.Max(current, target) : current;
        var meta = MetaData(ent.Owner);
        var name = meta.EntityPrototype?.Name ?? meta.EntityName;
        var title = ent.Comp.Kind switch
        {
            ClockworkObjectiveKind.Power or ClockworkObjectiveKind.Cultists or ClockworkObjectiveKind.Beacons =>
                Loc.GetString("clockwork-objective-progress", ("objective", name), ("current", displayedCurrent), ("target", target)),
            ClockworkObjectiveKind.Seals => Loc.GetString("clockwork-objective-seals-remaining",
                ("objective", name), ("remaining", completed ? 0 : snapshot.RemainingSeals), ("target", target)),
            ClockworkObjectiveKind.Ratvar => snapshot.Stage switch
            {
                ClockworkCultStage.SummoningArk => Loc.GetString("clockwork-objective-ratvar-ark"),
                ClockworkCultStage.HasRisen => Loc.GetString("clockwork-objective-ratvar-risen"),
                ClockworkCultStage.HasFallen => Loc.GetString("clockwork-objective-ratvar-fallen"),
                _ => name,
            },
            _ => name,
        };
        _meta.SetEntityName(ent.Owner, title);
    }
}
