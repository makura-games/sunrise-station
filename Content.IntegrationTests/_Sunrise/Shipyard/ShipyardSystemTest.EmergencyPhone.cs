using System.Linq;
using System.Numerics;
using Content.Server.Cargo.Systems;
using Content.Server.Mind;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Shipyard.BUI;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared._Sunrise.Shipyard.Events;
using Content.Shared.Access.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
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
    [TestCase(false, false, "move")]
    [TestCase(false, false, "drop")]
    [TestCase(false, false, "damage")]
    [TestCase(false, false, "delete")]
    public async Task EmergencyPhoneRechecksPassengersAndRefundsFifteenPercent(bool tickets, bool passengerBoards, string interruption = null)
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
        EntityUid otherMap = default;
        var pickedUp = false;
        var accountInitialized = false;

        void Call()
        {
            entities.EventBus.RaiseLocalEvent(phone, new ShipyardEmergencySellMessage(
                entities.GetNetEntity(console), entities.GetNetEntity(shuttle))
            {
                Actor = actor,
                UiKey = ShipyardEmergencyPhoneUiKey.Key,
            });
        }

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity("SunriseShipyardTestStation", MapCoordinates.Nullspace);
            stationSystem.AddGridToStation(station, map.Grid);
            maps.SetTile(map.Grid, new Vector2i(32, 32), new Tile(1));
            maps.SetTile(map.Grid, new Vector2i(3, 0), new Tile(1));
            console = entities.SpawnEntity("SunriseShipyardTestConsole", new EntityCoordinates(map.Grid, new Vector2(3.5f, 0.5f)));
            actor = entities.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f)));
            entities.RemoveComponent<SSDIndicatorComponent>(actor);
            entities.EnsureComponent<GodmodeComponent>(actor);
            phone = entities.SpawnEntity("SunriseShipyardEmergencyPhoneQuartermaster", map.GridCoords);
            entities.RemoveComponent<AccessReaderComponent>(phone);
            entities.GetComponent<ShipyardEmergencyPhoneComponent>(phone).VesselGroup = "test";
            pickedUp = entities.System<SharedHandsSystem>().TryPickupAnyHand(actor, phone);
            var grid = maps.CreateGridEntity(map.MapId);
            shuttle = grid.Owner;
            maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, new Tile(1));
            stationSystem.AddGridToStation(station, shuttle);
            var component = entities.GetComponent<ShipyardConsoleComponent>(console);
            component.CurrentShuttle = shuttle;
            component.CurrentShuttlePrice = VesselPrice;
            if (tickets)
            {
                component.CurrencyStackType = "SalvageTicket";
                entities.AddComponent<ShipyardCurrencyAccountComponent>(station).Balances["SalvageTicket"] = 0;
            }
            var bank = entities.GetComponent<StationBankAccountComponent>(station);
            accountInitialized = cargo.TrySetBankAccount((station, bank), CargoAccount, InitialBalance);

            otherMap = maps.CreateMap(out _);
            transform.SetCoordinates(shuttle, new EntityCoordinates(otherMap, new Vector2(2048, 0)));
            Call();
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(pickedUp, Is.True);
            Assert.That(accountInitialized, Is.True);
            Assert.That(stationSystem.GetLargestGrid(station), Is.EqualTo(map.Grid.Owner));
            Assert.That(entities.GetComponent<ShipyardEmergencyPhoneComponent>(phone).Caller, Is.Null);
        });
        await server.WaitPost(() =>
        {
            transform.SetCoordinates(shuttle, new EntityCoordinates(map.MapUid, Vector2.Zero));
            entities.DeleteEntity(otherMap);
            transform.SetWorldPosition(shuttle, transform.GetWorldPosition(map.Grid) + new Vector2(map.Grid.Comp.LocalAABB.Right + 128, 0));
            Call();
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(pickedUp, Is.True);
            Assert.That(accountInitialized, Is.True);
            Assert.That(stationSystem.GetLargestGrid(station), Is.EqualTo(map.Grid.Owner));
            Assert.That(entities.GetComponent<ShipyardEmergencyPhoneComponent>(phone).Caller, Is.Null);
        });
        await server.WaitPost(() =>
        {
            transform.SetWorldPosition(shuttle, transform.GetWorldPosition(map.Grid) + new Vector2(2048, 0));
            Call();
        });
        EntityUid effect = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<ShipyardEmergencyPhoneComponent>(phone).Caller, Is.EqualTo(actor));
            var doAfters = entities.GetComponent<DoAfterComponent>(actor).DoAfters.Values;
            var call = doAfters.Single(after => after.Args.Event is ShipyardEmergencyCallDoAfterEvent);
            Assert.That(call.Args.Hidden, Is.False);
            effect = entities.GetEntity(((ShipyardEmergencyCallDoAfterEvent) call.Args.Event).Effect);
            Assert.That(entities.EntityExists(effect), Is.True);
        });

        if (interruption != null)
        {
            await server.WaitPost(() =>
            {
                switch (interruption)
                {
                    case "move":
                        transform.SetCoordinates(actor, new EntityCoordinates(map.Grid, new Vector2(3.5f, 0.5f)));
                        break;
                    case "drop":
                        entities.System<SharedHandsSystem>().TryDrop(actor, phone);
                        break;
                    case "damage":
                        entities.RemoveComponent<GodmodeComponent>(actor);
                        var damage = new DamageSpecifier();
                        damage.DamageDict.Add("Blunt", 2);
                        entities.System<DamageableSystem>().TryChangeDamage(actor, damage, true);
                        break;
                    case "delete":
                        entities.DeleteEntity(phone);
                        break;
                }
            });
            await server.WaitRunTicks(pair.SecondsToTicks(53));
            await server.WaitAssertion(() =>
            {
                if (interruption != "delete")
                    Assert.That(entities.GetComponent<ShipyardEmergencyPhoneComponent>(phone).Caller, Is.Null);
                Assert.That(entities.EntityExists(effect), Is.False);
                Assert.That(entities.EntityExists(shuttle), Is.True);
                Assert.That(entities.GetComponent<ShipyardConsoleComponent>(console).CurrentShuttle, Is.EqualTo(shuttle));
                Assert.That(cargo.TryGetAccount((station, entities.GetComponent<StationBankAccountComponent>(station)), CargoAccount, out var balance), Is.True);
                Assert.That(balance, Is.EqualTo(InitialBalance));
            });
            await pair.CleanReturnAsync();
            return;
        }

        await server.WaitRunTicks(pair.SecondsToTicks(22));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<ShipyardEmergencyPhoneComponent>(phone).Caller, Is.Null);
            Assert.That(entities.EntityExists(effect), Is.False);
            Assert.That(entities.EntityExists(shuttle), Is.True);
            Assert.That(entities.GetComponent<ShipyardConsoleComponent>(console).CurrentShuttle, Is.EqualTo(shuttle));
            Assert.That(entities.System<UserInterfaceSystem>().TryGetUiState<ShipyardConsoleInterfaceState>(
                console, Content.Shared._Sunrise.Shipyard.ShipyardConsoleUiKey.Key, out var state), Is.True);
            Assert.That(state!.TransactionPending, Is.True);
        });
        await server.WaitPost(() =>
        {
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
