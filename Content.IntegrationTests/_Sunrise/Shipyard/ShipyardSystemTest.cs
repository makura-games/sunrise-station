using System.Collections.Generic;
using System.Numerics;

using Content.Server._Sunrise.Shipyard;
using Content.Server.Cargo.Systems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared._Sunrise.Shipyard.Events;
using Content.Shared._Sunrise.Shipyard.Prototypes;
using Content.Shared._Sunrise.Shipyard;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Interaction;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests._Sunrise.Shipyard;

[TestFixture]
[TestOf(typeof(ShipyardSystem))]
public sealed partial class ShipyardSystemTest
{
    private const int InitialBalance = 10_000;
    private const int VesselPrice = 1_000;
    private const int ExpectedSaleValue = 500;
    private const string TestVesselId = "SunriseShipyardTestVessel";

    private static readonly ProtoId<CargoAccountPrototype> CargoAccount = "Cargo";

    [Test]
    public async Task TicketPurchaseAndSaleUsePrototypePriceAndLeaveCargoAccountUntouched()
    {
        const string currency = "SalvageTicket";
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var testMap = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var cargo = entities.System<CargoSystem>();
        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;
        var accountInitialized = false;

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity("SunriseShipyardTestStation", MapCoordinates.Nullspace);
            entities.System<StationSystem>().AddGridToStation(station, testMap.Grid);
            console = entities.SpawnEntity("SunriseShipyardTestConsole", testMap.GridCoords);
            actor = entities.SpawnEntity("MobHuman", testMap.GridCoords);
            var bank = entities.GetComponent<StationBankAccountComponent>(station);
            accountInitialized = cargo.TrySetBankAccount((station, bank), CargoAccount, 123);
            entities.AddComponent<ShipyardCurrencyAccountComponent>(station).Balances[currency] = 1000;
            var component = entities.GetComponent<ShipyardConsoleComponent>(console);
            component.CurrencyStackType = currency;
            component.PurchaseDelay = TimeSpan.Zero;
            component.SaleDelay = TimeSpan.Zero;
            entities.EventBus.RaiseLocalEvent(console, new ShipyardConsolePurchaseMessage(TestVesselId)
            {
                Actor = actor,
                UiKey = ShipyardConsoleUiKey.Key,
            });
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(accountInitialized, Is.True);
            Assert.That(entities.GetComponent<ShipyardCurrencyAccountComponent>(station).Balances[currency], Is.Zero);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            var component = entities.GetComponent<ShipyardConsoleComponent>(console);
            Assert.That(component.CurrentShuttle, Is.Not.Null);
            Assert.That(component.CurrentShuttlePrice, Is.EqualTo(VesselPrice));
            Assert.That(entities.System<StationSystem>().GetOwningStation(component.CurrentShuttle.Value), Is.EqualTo(station));
        });
        await server.WaitPost(() =>
        {
            entities.EventBus.RaiseLocalEvent(console, new ShipyardConsoleSellMessage
            {
                Actor = actor,
                UiKey = ShipyardConsoleUiKey.Key,
            });
        });
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            var bank = entities.GetComponent<StationBankAccountComponent>(station);
            Assert.That(cargo.TryGetAccount((station, bank), CargoAccount, out var balance), Is.True);
            Assert.That(balance, Is.EqualTo(123));
            Assert.That(entities.GetComponent<ShipyardCurrencyAccountComponent>(station).Balances[currency], Is.EqualTo(ExpectedSaleValue));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CancelledPurchaseRefundsOriginalCurrency()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        EntityUid station = default;
        EntityUid console = default;
        var reservedBalance = -1;

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity("SunriseShipyardTestStation", MapCoordinates.Nullspace);
            entities.System<StationSystem>().AddGridToStation(station, map.Grid);
            console = entities.SpawnEntity("SunriseShipyardTestConsole", map.GridCoords);
            var actor = entities.SpawnEntity("MobHuman", map.GridCoords);
            var account = entities.AddComponent<ShipyardCurrencyAccountComponent>(station);
            account.Balances["Steel"] = VesselPrice;
            var component = entities.GetComponent<ShipyardConsoleComponent>(console);
            component.CurrencyStackType = "Steel";
            component.PurchaseDelay = TimeSpan.Zero;
            entities.EventBus.RaiseLocalEvent(console, new ShipyardConsolePurchaseMessage(TestVesselId)
            {
                Actor = actor,
                UiKey = ShipyardConsoleUiKey.Key,
            });
            reservedBalance = account.Balances["Steel"];
            component.CurrencyStackType = "SalvageTicket";
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var account = entities.GetComponent<ShipyardCurrencyAccountComponent>(station);
            Assert.Multiple(() =>
            {
                Assert.That(reservedBalance, Is.Zero);
                Assert.That(account.Balances["Steel"], Is.EqualTo(VesselPrice));
                Assert.That(account.Balances.GetValueOrDefault("SalvageTicket"), Is.Zero);
                Assert.That(entities.GetComponent<ShipyardConsoleComponent>(console).CurrentShuttle, Is.Null);
                Assert.That(entities.GetComponent<StationDataComponent>(station).Grids, Is.EquivalentTo(new[] { map.Grid.Owner }));
            });
        });
        await pair.CleanReturnAsync();
    }

    [TestPrototypes]
    private const string TestPrototypes = """
        - type: entity
          id: SunriseShipyardTestStation
          parent:
          - BaseStation
          - BaseStationCargo

        - type: entity
          id: SunriseShipyardTestConsole
          parent: BaseComputerShipyard
          components:
          - type: ShipyardConsole
            account: Cargo
            vesselGroup: test
            sellRate: 0.5
            maxSellDistance: 10000

        - type: shipyardVessel
          id: SunriseShipyardTestVessel
          name: shipyard-vessel-salvage-mining-name
          description: shipyard-vessel-salvage-mining-description
          price: 1000
          group: test
          gridPath: /Maps/Shuttles/shittle.yml

        - type: shipyardVessel
          id: SunriseShipyardDockTestVessel
          parent: SunriseShipyardTestVessel
          gridPath: /Maps/Shuttles/mining.yml
        """;

    [Test]
    public async Task PurchaseAndSellShuttle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var testMap = await pair.CreateTestMap();

        var entities = server.ResolveDependency<IEntityManager>();
        var cargo = entities.System<CargoSystem>();
        var stationSystem = entities.System<StationSystem>();
        ProtoId<ShipyardVesselPrototype> testVessel = "SunriseShipyardDockTestVessel";

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid shuttle = default;
        EntityUid protectedDock = default;
        var accountInitialized = false;

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity("SunriseShipyardTestStation", MapCoordinates.Nullspace);
            stationSystem.AddGridToStation(station, testMap.Grid);

            entities.System<SharedMapSystem>().SetTile(testMap.Grid, new Vector2i(30, 0), new Tile(1));
            protectedDock = entities.SpawnEntity("AirlockShuttle", new EntityCoordinates(testMap.Grid, new Vector2(30.5f, 0.5f)));
            entities.AddComponent<PriorityDockComponent>(protectedDock).Tag = "DockEmergency";

            console = entities.SpawnEntity("SunriseShipyardTestConsole", testMap.GridCoords);
            actor = entities.SpawnEntity("MobHuman", testMap.GridCoords);

            var bank = entities.GetComponent<StationBankAccountComponent>(station);
            accountInitialized = cargo.TrySetBankAccount((station, bank), CargoAccount, InitialBalance);

            var consoleComponent = entities.GetComponent<ShipyardConsoleComponent>(console);
            consoleComponent.PurchaseDelay = TimeSpan.Zero;
            consoleComponent.SaleDelay = TimeSpan.Zero;

            var purchase = new ShipyardConsolePurchaseMessage(testVessel)
            {
                Actor = actor,
                UiKey = ShipyardConsoleUiKey.Key,
            };
            entities.EventBus.RaiseLocalEvent(console, purchase);

        });
        await server.WaitAssertion(() =>
        {
            Assert.That(accountInitialized, Is.True);
            var bank = entities.GetComponent<StationBankAccountComponent>(station);
            var consoleComponent = entities.GetComponent<ShipyardConsoleComponent>(console);
            Assert.That(cargo.TryGetAccount((station, bank), CargoAccount, out var balance), Is.True);
            Assert.That(balance, Is.EqualTo(InitialBalance - VesselPrice));
            Assert.That(consoleComponent.CurrentShuttle, Is.Null);
        });

        // Нулевая задержка завершается в следующем ShipyardSystem.Update().
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var consoleComponent = entities.GetComponent<ShipyardConsoleComponent>(console);
            Assert.That(consoleComponent.CurrentShuttle, Is.Not.Null);

            shuttle = consoleComponent.CurrentShuttle.Value;
            Assert.Multiple(() =>
            {
                Assert.That(entities.EntityExists(shuttle), Is.True);
                Assert.That(stationSystem.GetOwningStation(shuttle), Is.EqualTo(station));
                Assert.That(entities.GetComponent<StationDataComponent>(station).Grids, Does.Contain(shuttle));
                Assert.That(consoleComponent.CurrentShuttlePrice, Is.EqualTo(VesselPrice));
                Assert.That(consoleComponent.CurrentShuttleVessel, Is.EqualTo(testVessel));
                Assert.That(consoleComponent.InitialShuttleAppraisal, Is.GreaterThan(0));
                Assert.That(entities.GetComponent<DockingComponent>(protectedDock).Docked, Is.False);
            });
            Assert.That(entities.System<DockingSystem>().GetDockingConfig(shuttle, testMap.Grid, "DockEmergency"), Is.Not.Null);

        });
        await server.WaitPost(() =>
        {
            var sale = new ShipyardConsoleSellMessage
            {
                Actor = actor,
                UiKey = ShipyardConsoleUiKey.Key,
            };
            entities.EventBus.RaiseLocalEvent(console, sale);
        });

        // Нулевая задержка завершается в следующем ShipyardSystem.Update().
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var bank = entities.GetComponent<StationBankAccountComponent>(station);
            var consoleComponent = entities.GetComponent<ShipyardConsoleComponent>(console);

            Assert.That(cargo.TryGetAccount((station, bank), CargoAccount, out var balance), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(balance, Is.EqualTo(InitialBalance - VesselPrice + ExpectedSaleValue));
                Assert.That(entities.EntityExists(shuttle), Is.False);
                Assert.That(entities.GetComponent<StationDataComponent>(station).Grids, Does.Not.Contain(shuttle));
                Assert.That(consoleComponent.CurrentShuttle, Is.Null);
                Assert.That(consoleComponent.CurrentShuttlePrice, Is.Zero);
                Assert.That(consoleComponent.CurrentShuttleVessel, Is.Null);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SellMessageOutOfRangeDoesNotQueueSale()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var testMap = await pair.CreateTestMap();

        var entities = server.ResolveDependency<IEntityManager>();
        var cargo = entities.System<CargoSystem>();
        var interaction = entities.System<SharedInteractionSystem>();
        var shipyard = entities.System<ShipyardSystem>();
        var stationSystem = entities.System<StationSystem>();
        var transform = entities.System<SharedTransformSystem>();

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid shuttle = default;
        var accountInitialized = false;

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity("SunriseShipyardTestStation", MapCoordinates.Nullspace);
            stationSystem.AddGridToStation(station, testMap.Grid);

            console = entities.SpawnEntity("SunriseShipyardTestConsole", testMap.GridCoords);
            actor = entities.SpawnEntity("MobHuman", testMap.GridCoords);
            shuttle = entities.SpawnEntity(null, testMap.GridCoords);

            var bank = entities.GetComponent<StationBankAccountComponent>(station);
            accountInitialized = cargo.TrySetBankAccount((station, bank), CargoAccount, InitialBalance);

            var consoleComponent = entities.GetComponent<ShipyardConsoleComponent>(console);
            consoleComponent.CurrentShuttle = shuttle;
            consoleComponent.CurrentShuttlePrice = VesselPrice;
            consoleComponent.SaleDelay = TimeSpan.Zero;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(accountInitialized, Is.True);
            Assert.That(interaction.InRangeAndAccessible((actor, null), (console, null)), Is.True);
            Assert.That(shipyard.CanSell((console, null), actor, out var reason), Is.True);
            Assert.That(reason, Is.Null);
        });

        await server.WaitPost(() =>
        {
            var consolePosition = transform.GetWorldPosition(console);
            transform.SetWorldPosition(actor,
                consolePosition + new Vector2(SharedInteractionSystem.InteractionRange + 10f, 0f));
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(interaction.InRangeAndAccessible((actor, null), (console, null)), Is.False);
            Assert.That(shipyard.CanSell((console, null), actor, out var reason), Is.False);
            Assert.That(reason, Is.EqualTo("interaction-system-user-interaction-cannot-reach"));
        });

        await server.WaitPost(() =>
        {
            var sale = new ShipyardConsoleSellMessage
            {
                Actor = actor,
                UiKey = ShipyardConsoleUiKey.Key,
            };
            entities.EventBus.RaiseLocalEvent(console, sale);
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var bank = entities.GetComponent<StationBankAccountComponent>(station);
            var consoleComponent = entities.GetComponent<ShipyardConsoleComponent>(console);

            Assert.That(cargo.TryGetAccount((station, bank), CargoAccount, out var balance), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(balance, Is.EqualTo(InitialBalance));
                Assert.That(entities.EntityExists(shuttle), Is.True);
                Assert.That(consoleComponent.CurrentShuttle, Is.EqualTo(shuttle));
            });
        });

        await pair.CleanReturnAsync();
    }
}
