using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.Objectives.Components;
using Content.Server.Objectives;
using Content.Server.Objectives.Components;
using Content.Server.Store.Conditions;
using Content.Shared.Mind;
using Content.Shared.Objectives.Components;
using Content.Shared.Random;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.Station.Components;
using Content.Shared.Store;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Research;

#pragma warning disable RA0002 // Тест подготавливает изолированное состояние компонентов напрямую.
[TestFixture]
public sealed class ResearchSabotageObjectiveTest : GameTest
{
    private const string PrimaryTechnology = "SunriseTestObjectivePrimary";
    private const string SecondaryTechnology = "SunriseTestObjectiveSecondary";
    private static readonly ProtoId<WeightedRandomPrototype> OtherObjectiveGroup = "TraitorObjectiveGroupOther";
    private static readonly ProtoId<WeightedRandomPrototype> SabotageObjectiveGroup = "TraitorObjectiveGroupSabotage";
    private static readonly ProtoId<ListingPrototype> ResearchSiphonListing = "UplinkResearchDataSiphon";

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task TheftObjectiveUnlocksFreeRelay()
    {
        await Server.WaitAssertion(() =>
        {
            var mindUid = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var mind = SEntMan.AddComponent<MindComponent>(mindUid);
            var objective = SEntMan.SpawnEntity("SunriseStealResearchDataObjective", MapCoordinates.Nullspace);
            var listing = SProtoMan.Index(ResearchSiphonListing);
            var args = new ListingConditionArgs(mindUid, null, listing, SEntMan);
            var unlock = listing.Conditions!.OfType<ObjectiveUnlockCondition>().Single();
            var stock = listing.Conditions.OfType<ListingLimitedStockCondition>().Single();

            Assert.Multiple(() =>
            {
                Assert.That(unlock.Condition(args), Is.False);
                Assert.That(stock.Stock, Is.EqualTo(1));
                Assert.That(listing.ProductEntity.ToString(), Is.EqualTo("SunriseResearchDataSiphon"));
                Assert.That(listing.Categories, Does.Contain(new ProtoId<StoreCategoryPrototype>("UplinkObjective")));
                Assert.That(listing.OriginalCost, Is.Empty);
            });

            mind.Objectives.Add(objective);
            Assert.That(unlock.Condition(args), Is.True);
        });
    }

    [TestPrototypes]
    private const string Prototypes = """
        - type: technology
          id: SunriseTestObjectivePrimary
          name: research-technology-sunrise-test-objective-primary
          icon:
            sprite: Interface/Misc/research_disciplines.rsi
            state: experimental
          discipline: Experimental
          tier: 1

        - type: technology
          id: SunriseTestObjectiveSecondary
          name: research-technology-sunrise-test-objective-secondary
          icon:
            sprite: Interface/Misc/research_disciplines.rsi
            state: experimental
          discipline: Experimental
          tier: 1
        """;

    [Test]
    public async Task TheftTargetUsesUniqueTechnologyProgress()
    {
        var objectives = Server.System<ObjectivesSystem>();
        EntityUid objectiveUid = default;
        EntityUid mindUid = default;
        MindComponent mind = default!;
        int target = 0;

        await Server.WaitPost(() =>
        {
            mindUid = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            mind = SEntMan.AddComponent<MindComponent>(mindUid);
            objectiveUid = SEntMan.SpawnEntity("SunriseStealResearchDataObjective", MapCoordinates.Nullspace);

            var assigned = new ObjectiveAssignedEvent(mindUid, mind);
            SEntMan.EventBus.RaiseLocalEvent(objectiveUid, ref assigned);

            target = SEntMan.GetComponent<NumberObjectiveComponent>(objectiveUid).Target;
            var condition = SEntMan.GetComponent<StealResearchDataConditionComponent>(objectiveUid);
            condition.DownloadedTechnologies.Add(PrimaryTechnology);
            condition.DownloadedTechnologies.Add(PrimaryTechnology);
            condition.DownloadedTechnologies.Add(SecondaryTechnology);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(target, Is.InRange(5, 14));
                Assert.That(objectives.GetProgress(objectiveUid, (mindUid, mind)),
                    Is.EqualTo(2f / target).Within(0.0001f));
            });
        });
    }

    [Test]
    public async Task RequirementDistinguishesLimitedAndFullStationServers()
    {
        var map = await Pair.CreateTestMap();
        EntityUid theftRequirementUid = default;
        EntityUid fullRequirementUid = default;
        EntityUid mindUid = default;
        EntityUid serverUid = default;
        MindComponent mind = default!;

        await Server.WaitPost(() =>
        {
            mindUid = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            mind = SEntMan.AddComponent<MindComponent>(mindUid);

            theftRequirementUid = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var theftRequirement = SEntMan.AddComponent<ResearchServerObjectiveRequirementComponent>(theftRequirementUid);
            theftRequirement.AllowLimitedServers = true;

            fullRequirementUid = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.AddComponent<ResearchServerObjectiveRequirementComponent>(fullRequirementUid);

            var stationUid = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var stationMember = SEntMan.AddComponent<StationMemberComponent>(map.Grid.Owner);
            stationMember.Station = stationUid;

            serverUid = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.AddComponent<ResearchServerComponent>(serverUid);
            var database = SEntMan.AddComponent<TechnologyDatabaseComponent>(serverUid);
            database.MaximumTechnologyTier = 2;

            Assert.Multiple(() =>
            {
                Assert.That(CheckRequirement(theftRequirementUid, mindUid, mind), Is.True);
                Assert.That(CheckRequirement(fullRequirementUid, mindUid, mind), Is.False);
            });

            database.MaximumTechnologyTier = null;
            Assert.That(CheckRequirement(fullRequirementUid, mindUid, mind), Is.True);

            SEntMan.RemoveComponent<StationMemberComponent>(map.Grid.Owner);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(CheckRequirement(theftRequirementUid, mindUid, mind), Is.False);
                Assert.That(CheckRequirement(fullRequirementUid, mindUid, mind), Is.False);
            });
        });
    }

    [Test]
    public async Task TheftObjectiveHasIncreasedWeight()
    {
        float theftWeight = 0;
        bool hasOverheat = false;

        await Server.WaitPost(() =>
        {
            var otherGroup = SProtoMan.Index(OtherObjectiveGroup);
            var sabotageGroup = SProtoMan.Index(SabotageObjectiveGroup);
            theftWeight = otherGroup.Weights["SunriseStealResearchDataObjective"];
            hasOverheat = sabotageGroup.Weights.ContainsKey("SunriseOverheatResearchServerObjective");
        });

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(theftWeight, Is.EqualTo(2));
                Assert.That(hasOverheat, Is.False);
            });
        });
    }

    private bool CheckRequirement(EntityUid requirementUid, EntityUid mindUid, MindComponent mind)
    {
        var ev = new RequirementCheckEvent(mindUid, mind);
        SEntMan.EventBus.RaiseLocalEvent(requirementUid, ref ev);
        return !ev.Cancelled;
    }
}
