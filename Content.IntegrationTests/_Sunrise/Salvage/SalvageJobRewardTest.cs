using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server.Cargo.Systems;
using Content.Server.Salvage.JobBoard;
using Content.Server.Station.Systems;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Labels.EntitySystems;
using Content.Shared.Salvage.JobBoard;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests._Sunrise.Salvage;

[TestFixture]
[TestOf(typeof(SalvageJobBoardSystem))]
public sealed class SalvageJobRewardTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: SunriseSalvageRewardTestStation
          parent: [BaseStation, BaseStationCargo]
          components:
          - type: StationBankAccount
            increasePerSecond: 0
          - type: SalvageJobsData
            rankThresholds:
              0:
                title: salvage-job-rank-title-0
                bountyGroup: SalvageJobTier1
              1:
                title: salvage-job-rank-title-1
                bountyGroup: SalvageJobTier2
            maxRank:
              title: salvage-job-rank-title-MAX

        - type: entity
          id: SunriseSalvageRewardOtherTestStation
          parent: SunriseSalvageRewardTestStation
          components:
          - type: SalvageJobsData
            rankThresholds:
              0:
                title: salvage-job-rank-title-2
                bountyGroup: SalvageJobTier1

        - type: Tag
          id: SunriseSalvageRewardTestItem

        - type: entity
          id: SunriseSalvageRewardTestItem
          parent: BaseItem
          components:
          - type: Tag
            tags: [SunriseSalvageRewardTestItem]

        - type: entity
          id: SunriseSalvageSpecialRewardTestItem
          parent: BaseItem

        - type: cargoBounty
          id: SunriseSalvageTicketRewardTest
          reward: 1000
          itemRewards:
          - stack: SalvageTicket
            amount: 1005
          description: bounty-description-salvage-scrap
          group: SalvageJobTier1
          entries:
          - name: bounty-item-scrap
            amount: 1
            whitelist:
              tags: [SunriseSalvageRewardTestItem]

        - type: cargoBounty
          id: SunriseSalvageMixedRewardTest
          reward: 1000
          itemRewards:
          - stack: SalvageTicket
            amount: 1005
          - stack: Gold
            amount: 50
          - prototype: SunriseSalvageSpecialRewardTestItem
            amount: 2
          description: bounty-description-salvage-scrap
          group: SalvageJobTier1
          entries:
          - name: bounty-item-scrap
            amount: 1
            whitelist:
              tags: [SunriseSalvageRewardTestItem]

        - type: cargoBounty
          id: SunriseSalvageNoTicketRewardTest
          reward: 1000
          description: bounty-description-salvage-scrap
          group: SalvageJobTier1
          entries:
          - name: bounty-item-scrap
            amount: 1
            whitelist:
              tags: [SunriseSalvageRewardTestItem]
        """;

    [TestCase("SunriseSalvageTicketRewardTest", 1005, 0, 0)]
    [TestCase("SunriseSalvageMixedRewardTest", 1005, 50, 2)]
    [TestCase("SunriseSalvageNoTicketRewardTest", 0, 0, 0)]
    public async Task SalePaysRewardsOnceAndOnlyUpdatesItsStation(string jobId, int expectedTickets, int expectedGold, int expectedItems)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var stationSystem = entities.System<StationSystem>();
        var containers = entities.System<SharedContainerSystem>();
        var ui = entities.System<UserInterfaceSystem>();
        EntityUid station = default;
        EntityUid otherStation = default;
        EntityUid board = default;
        EntityUid otherBoard = default;
        EntityUid crate = default;
        var initialBalance = 0;
        var otherInitialBalance = 0;
        var contained = false;
        var labelled = false;

        (int Amount, int Entities) CountReward(string stackType)
        {
            var total = 0;
            var count = 0;
            var query = entities.EntityQueryEnumerator<StackComponent, TransformComponent>();
            while (query.MoveNext(out _, out var stack, out var xform))
            {
                if (stack.StackTypeId == stackType && xform.MapID == map.MapId)
                {
                    total += stack.Count;
                    count++;
                }
            }
            return (total, count);
        }

        void AssertItemRewards()
        {
            var tickets = CountReward("SalvageTicket");
            Assert.That(tickets.Amount, Is.EqualTo(expectedTickets));
            if (expectedTickets > 1)
                Assert.That(tickets.Entities, Is.LessThan(expectedTickets));
            Assert.That(CountReward("Gold").Amount, Is.EqualTo(expectedGold));

            var itemCount = 0;
            var query = entities.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID == "SunriseSalvageSpecialRewardTestItem" && xform.MapID == map.MapId)
                    itemCount++;
            }
            Assert.That(itemCount, Is.EqualTo(expectedItems));
        }

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity("SunriseSalvageRewardTestStation", MapCoordinates.Nullspace);
            stationSystem.AddGridToStation(station, map.Grid);
            var maps = entities.System<SharedMapSystem>();
            var otherGrid = maps.CreateGridEntity(map.MapId);
            maps.SetTile(otherGrid, Vector2i.Zero, new Tile(1));
            entities.System<SharedTransformSystem>().SetWorldPosition(otherGrid, new Vector2(100, 0));
            otherStation = entities.SpawnEntity("SunriseSalvageRewardOtherTestStation", MapCoordinates.Nullspace);
            stationSystem.AddGridToStation(otherStation, otherGrid);
            board = entities.SpawnEntity("ComputerSalvageJobBoard", map.GridCoords);
            otherBoard = entities.SpawnEntity("ComputerSalvageJobBoard", new EntityCoordinates(otherGrid, Vector2.Zero));
            entities.EventBus.RaiseLocalEvent(otherBoard,
                new BoundUIOpenedEvent(SalvageJobBoardUiKey.Key, otherBoard, otherBoard));
            initialBalance = entities.GetComponent<StationBankAccountComponent>(station).Accounts.Values.Sum();
            otherInitialBalance = entities.GetComponent<StationBankAccountComponent>(otherStation).Accounts.Values.Sum();
            crate = entities.SpawnEntity("CrateGenericSteel", map.GridCoords);
            var item = entities.SpawnEntity("SunriseSalvageRewardTestItem", map.GridCoords);
            contained = containers.Insert(item, containers.GetContainer(crate, "entity_storage"));
            var label = entities.SpawnEntity("PaperSalvageJobLabel", map.GridCoords);
            entities.GetComponent<JobBoardLabelComponent>(label).JobId = jobId;
            labelled = containers.Insert(label, containers.GetContainer(crate, LabelSystem.ContainerName));
            foreach (var reward in server.ProtoMan.Index<CargoBountyPrototype>(jobId).ItemRewards)
                entities.System<SharedCargoSystem>().GetItemRewardText(reward);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(contained && labelled, Is.True);
            Assert.That(entities.System<SalvageJobBoardSystem>().FulfillsSalvageJob(crate,
                (station, entities.GetComponent<SalvageJobsDataComponent>(station)), out _), Is.True);
            Assert.That(ui.TryGetUiState<SalvageJobBoardConsoleState>(otherBoard, SalvageJobBoardUiKey.Key, out var state), Is.True);
            Assert.That(state!.Title, Is.EqualTo("salvage-job-rank-title-2"));
        });
        await server.WaitPost(() =>
        {
            var sold = new EntitySoldEvent(new HashSet<EntityUid> { crate }, station);
            entities.EventBus.RaiseEvent(EventSource.Local, ref sold);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<StationBankAccountComponent>(station).Accounts.Values.Sum(), Is.EqualTo(initialBalance + 1000));
            Assert.That(entities.GetComponent<StationBankAccountComponent>(otherStation).Accounts.Values.Sum(), Is.EqualTo(otherInitialBalance));
            AssertItemRewards();
            Assert.That(ui.TryGetUiState<SalvageJobBoardConsoleState>(board, SalvageJobBoardUiKey.Key, out var state), Is.True);
            Assert.That(state!.Title, Is.EqualTo("salvage-job-rank-title-1"));
            Assert.That(ui.TryGetUiState<SalvageJobBoardConsoleState>(otherBoard, SalvageJobBoardUiKey.Key, out var otherState), Is.True);
            Assert.That(otherState!.Title, Is.EqualTo("salvage-job-rank-title-2"));
        });
        await server.WaitPost(() =>
        {
            var repeated = new EntitySoldEvent(new HashSet<EntityUid> { crate }, station);
            entities.EventBus.RaiseEvent(EventSource.Local, ref repeated);
            entities.DeleteEntity(crate);
        });
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<StationBankAccountComponent>(station).Accounts.Values.Sum(), Is.EqualTo(initialBalance + 1000));
            AssertItemRewards();
        });
        await pair.CleanReturnAsync();
    }
}
