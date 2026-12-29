#nullable enable

using Content.Server.Salvage.Magnet;
using Content.Server.Station.Systems;
using Content.Shared.Salvage.Expeditions;
using Content.Shared.Salvage.JobBoard;
using Content.Shared.Salvage.Magnet;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests._Sunrise.Shipyard;

public sealed partial class ShipyardSystemTest
{
    [TestPrototypes]
    private const string StationServicesPrototypes = """
        - type: entity
          id: SunriseShipyardServicesTestStation
          parent:
          - SunriseShipyardTestStation
          - BaseStationExpeditions
          - BaseStationMagnet
          - BaseStationSalvageJobs
          components:
          - type: SalvageExpeditionData
            nextOffer: 3600
          - type: SalvageMagnetData
            nextOffer: 3600
            offerCooldown: 60
        """;

    [Test]
    public async Task SalvageConsolesUseStationDataAfterGridJoinsStation()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var stationMap = await pair.CreateTestMap();
        var shuttleMap = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var stationSystem = entities.System<StationSystem>();
        var ui = entities.System<UserInterfaceSystem>();
        EntityUid station = default;
        EntityUid expedition = default;
        EntityUid magnet = default;
        EntityUid board = default;
        EntityUid actor = default;

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity("SunriseShipyardServicesTestStation", MapCoordinates.Nullspace);
            stationSystem.AddGridToStation(station, stationMap.Grid);
            expedition = entities.SpawnEntity("ComputerSalvageExpedition", shuttleMap.GridCoords);
            magnet = entities.SpawnEntity("SalvageMagnet", shuttleMap.GridCoords);
            board = entities.SpawnEntity("ComputerSalvageJobBoard", shuttleMap.GridCoords);
            actor = entities.SpawnEntity("MobHuman", shuttleMap.GridCoords);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(stationSystem.GetOwningStation(expedition), Is.Null);
            Assert.That(ui.TryGetUiState<SalvageExpeditionConsoleState>(expedition, SalvageConsoleUiKey.Expedition, out var state), Is.True);
            Assert.That(state!.Cooldown, Is.True);
        });

        await server.WaitPost(() =>
        {
            stationSystem.AddGridToStation(station, shuttleMap.Grid);
            entities.EventBus.RaiseLocalEvent(expedition, new BoundUIOpenedEvent(SalvageConsoleUiKey.Expedition, expedition, actor));
            entities.EventBus.RaiseLocalEvent(magnet, new BoundUIOpenedEvent(SalvageMagnetUiKey.Key, magnet, actor));
            entities.EventBus.RaiseLocalEvent(board, new BoundUIOpenedEvent(SalvageJobBoardUiKey.Key, board, actor));
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(stationSystem.GetOwningStation(expedition), Is.EqualTo(station));
            Assert.That(stationSystem.GetOwningStation(magnet), Is.EqualTo(station));
            Assert.That(stationSystem.GetOwningStation(board), Is.EqualTo(station));

            Assert.That(ui.TryGetUiState<SalvageExpeditionConsoleState>(expedition, SalvageConsoleUiKey.Expedition, out var expeditionState), Is.True);
            Assert.That(expeditionState!.Cooldown, Is.False);
            Assert.That(expeditionState.NextOffer, Is.EqualTo(entities.GetComponent<SalvageExpeditionDataComponent>(station).NextOffer));
            Assert.That(ui.TryGetUiState<SalvageMagnetBoundUserInterfaceState>(magnet, SalvageMagnetUiKey.Key, out var magnetState), Is.True);
            Assert.That(magnetState!.Offers, Is.EquivalentTo(entities.GetComponent<SalvageMagnetDataComponent>(station).Offered));
            Assert.That(magnetState.Offers, Is.Not.Empty);
            Assert.That(magnetState.Cooldown, Is.EqualTo(entities.GetComponent<SalvageMagnetDataComponent>(station).OfferCooldown));
            Assert.That(ui.TryGetUiState<SalvageJobBoardConsoleState>(board, SalvageJobBoardUiKey.Key, out var boardState), Is.True);
            Assert.That(boardState!.Title, Is.EqualTo("salvage-job-rank-title-0"));
            Assert.That(boardState.AvailableJobs, Is.Not.Empty);
        });
        await pair.CleanReturnAsync();
    }
}
