using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.Cargo.Components;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Sunrise.Cargo;

#pragma warning disable RA0002 // Tests prepare isolated component state directly.
[TestFixture]
public sealed partial class StationDebtTest : GameTest
{
    private sealed partial class StationDebtObserverSystem : EntitySystem
    {
        public readonly List<bool> Transitions = [];

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<StationDebtChangedEvent>(OnStationDebtChanged);
        }

        private void OnStationDebtChanged(ref StationDebtChangedEvent args)
        {
            Transitions.Add(args.InDebt);
        }
    }

    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task DebtAnnouncementsOnlyOccurOnStateTransitions()
    {
        var cargo = Server.System<CargoSystem>();
        var observer = Server.System<StationDebtObserverSystem>();

        await Server.WaitPost(() =>
        {
            observer.Transitions.Clear();
            var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var bank = SEntMan.AddComponent<StationBankAccountComponent>(station);

            cargo.UpdateBankAccount((station, bank), -2501, "Cargo");
            Assert.Multiple(() =>
            {
                Assert.That(cargo.HasStationDebt((station, bank)), Is.True);
                Assert.That(SEntMan.HasComponent<StationDebtComponent>(station), Is.True);
                Assert.That(observer.Transitions, Is.EqualTo(new[] { true }));
            });

            cargo.UpdateBankAccount((station, bank), -1001, "Engineering");
            cargo.UpdateBankAccount((station, bank), 501, "Cargo");
            Assert.Multiple(() =>
            {
                Assert.That(cargo.HasStationDebt((station, bank)), Is.True);
                Assert.That(observer.Transitions, Is.EqualTo(new[] { true }));
            });

            cargo.UpdateBankAccount((station, bank), 1, "Engineering");
            Assert.Multiple(() =>
            {
                Assert.That(cargo.HasStationDebt((station, bank)), Is.False);
                Assert.That(SEntMan.HasComponent<StationDebtComponent>(station), Is.False);
                Assert.That(observer.Transitions, Is.EqualTo(new[] { true, false }));
            });
        });
    }

    [Test]
    public async Task DebtBlocksApprovalButAllowsRepayment()
    {
        var map = await Pair.CreateTestMap();
        var cargo = Server.System<CargoSystem>();

        await Server.WaitPost(() =>
        {
            var (station, bank, database, console, user) = CreateCargoScenario(map);
            cargo.UpdateBankAccount((station, bank), -2501, "Cargo");

            var regularOrder = AddOrder(database, 1);
            RaiseApproval(console, user, regularOrder.OrderId);
            Assert.That(regularOrder.Approved, Is.False);

            var emagged = SEntMan.AddComponent<EmaggedComponent>(console);
            emagged.EmagType = EmagType.Interaction;
            var emaggedOrder = AddOrder(database, 2);
            RaiseApproval(console, user, emaggedOrder.OrderId);
            Assert.That(emaggedOrder.Approved, Is.False);

            var approvedOrder = AddOrder(database, 3);
            approvedOrder.Approved = true;
            RaiseApproval(console, user, approvedOrder.OrderId);
            Assert.That(approvedOrder.Approved, Is.True);

            var balanceBeforeCash = bank.Accounts["Cargo"];
            var cash = SEntMan.SpawnEntity("SpaceCash100", map.GridCoords);
            var interaction = new InteractUsingEvent(user, cash, console, map.GridCoords);
            SEntMan.EventBus.RaiseLocalEvent(console, interaction);
            Assert.Multiple(() =>
            {
                Assert.That(interaction.Handled, Is.True);
                Assert.That(bank.Accounts["Cargo"], Is.EqualTo(balanceBeforeCash + 100));
                Assert.That(cargo.HasStationDebt((station, bank)), Is.True);
            });

            cargo.UpdateBankAccount((station, bank), 401, "Cargo");
            Assert.That(cargo.HasStationDebt((station, bank)), Is.False);
        });
    }

    private (EntityUid Station,
        StationBankAccountComponent Bank,
        StationCargoOrderDatabaseComponent Database,
        EntityUid Console,
        EntityUid User) CreateCargoScenario(TestMapData map)
    {
        var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
        var bank = SEntMan.AddComponent<StationBankAccountComponent>(station);
        var stationData = SEntMan.AddComponent<StationDataComponent>(station);
        stationData.Grids.Add(map.Grid);
        SEntMan.AddComponent<StationMemberComponent>(map.Grid).Station = station;

        var database = SEntMan.AddComponent<StationCargoOrderDatabaseComponent>(station);
        foreach (var account in bank.Accounts.Keys)
        {
            database.Orders[account] = [];
        }

        var console = SEntMan.SpawnEntity(null, map.GridCoords);
        SEntMan.AddComponent<CargoOrderConsoleComponent>(console);
        var user = SEntMan.SpawnEntity(null, map.GridCoords);
        return (station, bank, database, console, user);
    }

    private static CargoOrderData AddOrder(StationCargoOrderDatabaseComponent database, int id)
    {
        var order = new CargoOrderData(id, "CrateFunWaterGuns", 1, "Tester", "Test", "Cargo");
        database.Orders["Cargo"].Add(order);
        return order;
    }

    private void RaiseApproval(EntityUid console, EntityUid user, int orderId)
    {
        var message = new CargoConsoleApproveOrderMessage(orderId) { Actor = user };
        SEntMan.EventBus.RaiseLocalEvent(console, message);
    }
}
