#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Scenarios;
using Content.Server._Sunrise.StationEvents.Components;
using Content.Server.GameTicking.Presets;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.Station.Components;
using Content.Server.StationEvents.Components;
using Content.Shared._Sunrise.Scenarios;
using Content.Shared.EntityTable;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Scenarios;

/// <summary>
/// Требования Лаваленда к своим режимам и ролям, которых не знает общая проверка сценариев.
/// </summary>
[TestOf(typeof(ScenarioRoundPrototype))]
public sealed class LavalandPrototypeTest : GameTest
{
    private const string Round = "SunriseLavaland";

    private static readonly ProtoId<ScenarioPrototype> Scenario = "SunriseLavaland";

    /// <summary>
    /// Правила, которым нужен космос вокруг станции, своя карта рядом с ней или точка позднего входа.
    /// </summary>
    private static readonly Type[] SpaceRules =
    [
        typeof(ImmovableRodRuleComponent),
        typeof(LateJoinSpawnRuleComponent),
        typeof(LoadMapRuleComponent),
        typeof(MeteorSwarmComponent),
        typeof(SpaceSpawnRuleComponent),
    ];

    [SidedDependency(Side.Server)] private readonly EntityTableSystem _entityTable = default!;

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    [RunOnSide(Side.Server)]
    [Description("Walks every preset of the pool down to its scheduled events.")]
    public void PresetsNeedNoSpace()
    {
        var pool = SProtoMan.Index<ScenarioRoundPrototype>(Round).PresetPool!.Value;
        var queue = new Queue<EntProtoId>(SProtoMan.Index(pool).Presets.Keys
            .SelectMany(preset => SProtoMan.Index<GamePresetPrototype>(preset).Rules));
        var rules = new HashSet<EntProtoId>();

        while (queue.TryDequeue(out var id))
        {
            if (!rules.Add(id))
                continue;

            foreach (var child in GetChildren(SProtoMan.Index(id)))
            {
                queue.Enqueue(child);
            }
        }

        using (Assert.EnterMultipleScope())
        {
            foreach (var id in rules)
            {
                var needs = SpaceRules.Where(rule => SProtoMan.Index(id).HasComp(rule, SEntMan.ComponentFactory));
                Assert.That(needs, Is.Empty, $"{id} cannot happen on a planet");
            }

            // Иначе пустое расписание прошло бы проверку.
            Assert.That(rules.Any(id => SProtoMan.Index(id).HasComp<StationEventComponent>(SEntMan.ComponentFactory)));
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("The tab of the scenario in the lobby offers only roles that its maps have a place for.")]
    public void EveryRoleOfTheTabHasPlace()
    {
        var pool = SProtoMan.Index<ScenarioRoundPrototype>(Round).MapPool!.Value;
        var places = new HashSet<ProtoId<JobPrototype>>();
        foreach (var station in SProtoMan.Index(pool).Maps.SelectMany(map => SProtoMan.Index(map).Stations.Values))
        {
            var components = station.StationComponentOverrides;
            if (components.TryGetComponent<StationJobsComponent>(SEntMan.ComponentFactory, out var jobs))
                places.UnionWith(jobs.SetupAvailableJobs.Keys);
        }

        var scenario = SProtoMan.Index(Scenario);
        var offered = SProtoMan.EnumeratePrototypes<JobPrototype>()
            .Where(job => job.SetPreference && !Pair.IsTestPrototype(job))
            .Select(job => new ProtoId<JobPrototype>(job.ID))
            .Where(job => scenario.AllowsJob(job, SProtoMan));

        Assert.That(offered, Is.SubsetOf(places));
    }

    /// <summary>
    /// Правила, которые добавляет другое правило: сразу или по расписанию.
    /// </summary>
    private IEnumerable<EntProtoId> GetChildren(EntityPrototype rule)
    {
        var factory = SEntMan.ComponentFactory;

        if (rule.TryComp<SubGamemodesComponent>(out var modes, factory))
        {
            foreach (var entry in modes.Rules)
            {
                if (entry.PrototypeId is { } mode)
                    yield return mode;
            }
        }

        if (rule.TryComp<BasicStationEventSchedulerComponent>(out var basic, factory))
        {
            foreach (var (scheduled, _) in _entityTable.ListSpawns(basic.ScheduledGameRules))
            {
                yield return scheduled;
            }
        }

        if (rule.TryComp<RampingStationEventSchedulerComponent>(out var ramping, factory))
        {
            foreach (var (scheduled, _) in _entityTable.ListSpawns(ramping.ScheduledGameRules))
            {
                yield return scheduled;
            }
        }
    }
}
