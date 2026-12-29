using System.Numerics;
using Content.Server.Cargo.Systems;
using Content.Server.Mind;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Shipyard.BUI;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared.Access.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.DoAfter;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.SSDIndicator;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests._Sunrise.Shipyard;

public sealed partial class ShipyardSystemTest
{
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task EmergencyPhoneRechecksPassengersAndRefundsFifteenPercent(bool tickets, bool passengerBoards)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var stationSystem = entities.System<StationSystem>();
        var transform = entities.System<SharedTransformSystem>();
        var maps = entities.System<SharedMapSystem>();
        var cargo = entities.System<CargoSystem>();
        EntityUid station = default;
        EntityUid console = default;
        EntityUid phone = default;
        EntityUid actor = default;
        EntityUid shuttle = default;
        DoAfter call = default!;

        void Call()
        {
            entities.EventBus.RaiseLocalEvent(phone, new ShipyardEmergencySellMessage(
                entities.GetNetEntity(console), entities.GetNetEntity(shuttle))
            {
                Actor = actor,
                UiKey = ShipyardEmergencyPhoneUiKey.Key,
            });
        }

        await server.WaitAssertion(() =>
        {
            station = entities.SpawnEntity("ShipyardTestStation", MapCoordinates.Nullspace);
            stationSystem.AddGridToStation(station, map.Grid);
            maps.SetTile(map.Grid, new Vector2i(32, 32), new Tile(1));
            maps.SetTile(map.Grid, new Vector2i(3, 0), new Tile(1));
            console = entities.SpawnEntity("ShipyardTestConsole", new EntityCoordinates(map.Grid, new Vector2(3.5f, 0.5f)));
            actor = entities.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f)));
            entities.RemoveComponent<SSDIndicatorComponent>(actor);
            entities.EnsureComponent<GodmodeComponent>(actor);
            phone = entities.SpawnEntity("SunriseShipyardEmergencyPhoneQuartermaster", map.GridCoords);
            entities.RemoveComponent<AccessReaderComponent>(phone);
            entities.GetComponent<ShipyardEmergencyPhoneComponent>(phone).VesselGroup = "test";
            Assert.That(entities.System<SharedHandsSystem>().TryPickupAnyHand(actor, phone), Is.True);
            var grid = maps.CreateGridEntity(map.MapId);
            shuttle = grid.Owner;
            maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, new Tile(1));
            stationSystem.AddGridToStation(station, shuttle);
            Assert.That(stationSystem.GetLargestGrid(station), Is.EqualTo(map.Grid.Owner));
            var component = entities.GetComponent<ShipyardConsoleComponent>(console);
            component.CurrentShuttle = shuttle;
            component.CurrentShuttlePrice = VesselPrice;
            if (tickets)
            {
                component.CurrencyStackType = "SalvageTicket";
                entities.AddComponent<ShipyardCurrencyAccountComponent>(station).Balances["SalvageTicket"] = 0;
            }
            var bank = entities.GetComponent<StationBankAccountComponent>(station);
            Assert.That(cargo.TrySetBankAccount((station, bank), CargoAccount, InitialBalance), Is.True);

            var otherMap = maps.CreateMap(out _);
            transform.SetCoordinates(shuttle, new EntityCoordinates(otherMap, new Vector2(2048, 0)));
            Call();
            Assert.That(entities.GetComponent<DoAfterComponent>(actor).DoAfters, Is.Empty);
            transform.SetCoordinates(shuttle, new EntityCoordinates(map.MapUid, Vector2.Zero));
            entities.DeleteEntity(otherMap);
            transform.SetWorldPosition(shuttle, transform.GetWorldPosition(map.Grid) + new Vector2(128, 0));
            Call();
            Assert.That(entities.GetComponent<DoAfterComponent>(actor).DoAfters, Is.Empty);

            transform.SetWorldPosition(shuttle, transform.GetWorldPosition(map.Grid) + new Vector2(2048, 0));
            Call();
            Assert.That(entities.GetComponent<DoAfterComponent>(actor).DoAfters, Has.Count.EqualTo(1));
            foreach (var activeCall in entities.GetComponent<DoAfterComponent>(actor).DoAfters.Values)
                call = activeCall;
        });

        await server.WaitRunTicks(pair.SecondsToTicks(22));
        await server.WaitAssertion(() =>
        {
            Assert.That(call.Cancelled, Is.False, $"Cancelled after {call.CancelledTime - call.StartTime}");
            Assert.That(call.Completed, Is.True);
            Assert.That(entities.EntityExists(shuttle), Is.True);
            Assert.That(entities.GetComponent<ShipyardConsoleComponent>(console).CurrentShuttle, Is.EqualTo(shuttle));
            Assert.That(entities.System<UserInterfaceSystem>().TryGetUiState<ShipyardConsoleInterfaceState>(
                console, Content.Shared._Sunrise.Shipyard.ShipyardConsoleUiKey.Key, out var state), Is.True);
            Assert.That(state!.TransactionPending, Is.True);
            if (!passengerBoards)
                return;

            var passenger = entities.SpawnEntity("MobHuman", new EntityCoordinates(shuttle, new Vector2(0.5f, 0.5f)));
            var minds = entities.System<MindSystem>();
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind, passenger);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(31));
        await server.WaitAssertion(() =>
        {
            var bank = entities.GetComponent<StationBankAccountComponent>(station);
            Assert.That(cargo.TryGetAccount((station, bank), CargoAccount, out var balance), Is.True);
            Assert.That(balance, Is.EqualTo(InitialBalance + (!tickets && !passengerBoards ? 150 : 0)));
            if (tickets)
                Assert.That(entities.GetComponent<ShipyardCurrencyAccountComponent>(station).Balances["SalvageTicket"], Is.EqualTo(150));
            Assert.That(entities.EntityExists(shuttle), Is.EqualTo(passengerBoards));
            Assert.That(entities.GetComponent<ShipyardConsoleComponent>(console).CurrentShuttle,
                Is.EqualTo(passengerBoards ? shuttle : (EntityUid?) null));
        });
        await pair.CleanReturnAsync();
    }
}
