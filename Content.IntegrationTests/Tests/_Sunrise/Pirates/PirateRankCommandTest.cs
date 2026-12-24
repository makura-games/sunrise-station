using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Salvage.JobBoard;
using Content.Server.Station.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Pirates;

[TestFixture]
public sealed class PirateRankCommandTest : GameTest
{
    private static readonly ProtoId<CargoMarketPrototype> BasicMarket = "pirateMarket";
    private static readonly ProtoId<CargoMarketPrototype> PirateMarket = "pirateMarketPirate";
    private static readonly ProtoId<CargoMarketPrototype> FreelanceMarket = "pirateMarketFreelance";
    private static readonly ProtoId<CargoMarketPrototype> BaronMarket = "pirateMarketBaron";
    private static readonly ProtoId<CargoAccountPrototype> PiratesAccount = "Pirates";
    private static readonly ProtoId<CargoProductPrototype> BaronProduct = "PirateMarketEmag";

    [Test]
    public async Task DebugRanksRestoreProgressAndMarkets()
    {
        var map = await Pair.CreateTestMap();
        var server = Pair.Server;
        var entities = server.EntMan;
        var host = server.ResolveDependency<IConsoleHost>();

        await server.WaitAssertion(() =>
        {
            var station = entities.SpawnEntity("PirateShuttleStation", map.GridCoords);
            var jobs = entities.System<SalvageJobBoardSystem>();
            entities.System<StationSystem>().AddGridToStation(station, map.Grid);
            var console = entities.SpawnEntity("ComputerCargoOrdersPirate", map.GridCoords);
            var orderConsole = entities.GetComponent<CargoOrderConsoleComponent>(console);
            var cargoSystem = entities.System<CargoSystem>();
            var data = entities.GetComponent<SalvageJobsDataComponent>(station);
            var cargo = entities.GetComponent<StationCargoOrderDatabaseComponent>(station);
            var entity = (station, data);
            Assert.That(cargoSystem.GetAvailableProducts((console, orderConsole)), Does.Not.Contain(BaronProduct));
            var firstJob = jobs.GetAvailableJobs(entity).First();
            Assert.That(jobs.TryCompleteSalvageJob(entity, firstJob), Is.True);
            var balance = entities.System<CargoSystem>().GetBalanceFromAccount(station, PiratesAccount);

            host.ExecuteCommand("piraterank max");
            Assert.That(jobs.IsMaxRank(entity), Is.True);
            Assert.That(jobs.GetAvailableJobs(entity), Is.Empty);
            Assert.That(cargo.Markets, Does.Contain(BasicMarket));
            Assert.That(cargo.Markets, Does.Contain(PirateMarket));
            Assert.That(cargo.Markets, Does.Contain(FreelanceMarket));
            Assert.That(cargo.Markets, Does.Contain(BaronMarket));
            Assert.That(cargoSystem.GetAvailableProducts((console, orderConsole)), Does.Contain(BaronProduct));
            Assert.That(entities.System<CargoSystem>().GetBalanceFromAccount(station, PiratesAccount), Is.EqualTo(balance));

            host.ExecuteCommand("piraterank 0");
            Assert.That(jobs.IsMaxRank(entity), Is.False);
            Assert.That(jobs.GetAvailableJobs(entity), Does.Not.Contain(firstJob));
            Assert.That(cargo.Markets, Does.Contain(BasicMarket));
            Assert.That(cargo.Markets, Does.Not.Contain(PirateMarket));
            Assert.That(cargo.Markets, Does.Not.Contain(FreelanceMarket));
            Assert.That(cargo.Markets, Does.Not.Contain(BaronMarket));
            Assert.That(cargoSystem.GetAvailableProducts((console, orderConsole)), Does.Not.Contain(BaronProduct));

            for (var i = 0; i < 2; i++)
                Assert.That(jobs.TryCompleteSalvageJob(entity, jobs.GetAvailableJobs(entity).First()), Is.True);

            host.ExecuteCommand("piraterank reset");
            Assert.That(jobs.GetRank(entity).Title.ToString(), Is.EqualTo("pirate-job-rank-title-1"));
            Assert.That(cargo.Markets, Does.Contain(PirateMarket));
            Assert.That(cargo.Markets, Does.Not.Contain(FreelanceMarket));
            Assert.That(cargo.Markets, Does.Not.Contain(BaronMarket));
            Assert.That(jobs.GetAvailableJobs(entity), Does.Not.Contain(firstJob));

            host.ExecuteCommand("piraterank 2");
            Assert.That(jobs.GetRank(entity).Title.ToString(), Is.EqualTo("pirate-job-rank-title-2"));
            Assert.That(cargo.Markets, Does.Contain(FreelanceMarket));
            Assert.That(jobs.TrySetPirateDebugRank(station, 999), Is.False);
            Assert.That(jobs.GetRank(entity).Title.ToString(), Is.EqualTo("pirate-job-rank-title-2"));
            host.ExecuteCommand("piraterank 1");
            Assert.That(jobs.GetRank(entity).Title.ToString(), Is.EqualTo("pirate-job-rank-title-1"));
            Assert.That(cargo.Markets, Does.Contain(PirateMarket));
            Assert.That(cargo.Markets, Does.Not.Contain(FreelanceMarket));
        });
    }

    [Test]
    public async Task ExplicitTargetChangesOnlySelectedStation()
    {
        var map = await Pair.CreateTestMap();
        var server = Pair.Server;
        var entities = server.EntMan;
        var host = server.ResolveDependency<IConsoleHost>();

        await server.WaitAssertion(() =>
        {
            var first = entities.SpawnEntity("PirateShuttleStation", map.GridCoords);
            var second = entities.SpawnEntity("PirateShuttleStation", map.GridCoords);
            var jobs = entities.System<SalvageJobBoardSystem>();
            var firstData = entities.GetComponent<SalvageJobsDataComponent>(first);
            var secondData = entities.GetComponent<SalvageJobsDataComponent>(second);

            Assert.That(jobs.IsMaxRank((first, firstData)), Is.False);
            Assert.That(jobs.IsMaxRank((second, secondData)), Is.False);

            host.ExecuteCommand($"piraterank max {entities.GetNetEntity(second)}");
            Assert.That(jobs.IsMaxRank((first, firstData)), Is.False);
            Assert.That(jobs.IsMaxRank((second, secondData)), Is.True);
        });
    }
}
