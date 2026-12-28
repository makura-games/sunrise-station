#nullable enable

using System.Numerics;
using Content.Server._Sunrise.Shipyard;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Shipyard;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared._Sunrise.Shipyard.Events;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests._Sunrise.Shipyard;

public sealed partial class ShipyardSystemTest
{
    [TestPrototypes]
    private const string WithdrawalPrototypes = """
        - type: entity
          id: SunriseShipyardWithdrawalRestrictedConsole
          parent: ShipyardTestConsole
          components:
          - type: AccessReader
            access: [[Captain]]
        """;

    [TestCase("ComputerShipyard", true)]
    [TestCase("SunriseComputerShipyardMining", true)]
    [TestCase("ComputerShipyardSecurity", false)]
    public async Task CurrencyWithdrawalPrototypeSetting(string prototype, bool allowed)
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var entities = pair.Server.ResolveDependency<IEntityManager>();
            var prototypes = pair.Server.ResolveDependency<IPrototypeManager>();
            var console = prototypes.Index<EntityPrototype>(prototype);
            Assert.That(console.TryComp<ShipyardConsoleComponent>(out var component, entities.ComponentFactory), Is.True);
            Assert.That(component!.AllowCurrencyWithdrawal, Is.EqualTo(allowed));
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("SalvageTicket", 75, 75, false)]
    [TestCase("Steel", 100, 30, false)]
    [TestCase("SalvageTicket", 75, 75, true)]
    public async Task WithdrawalConservesCurrencyAndRespectsStackLimit(
        string currency, int balance, int expectedAmount, bool handsFull)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var shipyard = entities.System<ShipyardSystem>();
        var hands = entities.System<SharedHandsSystem>();
        EntityUid station = default;
        EntityUid actor = default;
        var canWithdraw = false;
        var balanceAfterCheck = 0;

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity("ShipyardTestStation", MapCoordinates.Nullspace);
            entities.System<StationSystem>().AddGridToStation(station, map.Grid);
            var console = entities.SpawnEntity("ShipyardTestConsole", map.GridCoords);
            actor = entities.SpawnEntity("MobHuman", map.GridCoords);
            if (handsFull)
            {
                hands.PickupOrDrop(actor, entities.SpawnEntity("Crowbar", map.GridCoords));
                hands.PickupOrDrop(actor, entities.SpawnEntity("Screwdriver", map.GridCoords));
            }

            var component = entities.GetComponent<ShipyardConsoleComponent>(console);
            component.CurrencyStackType = currency;
            component.AllowCurrencyWithdrawal = true;
            var account = entities.AddComponent<ShipyardCurrencyAccountComponent>(station);
            account.Balances[currency] = balance;
            account.Balances["Doubloon"] = 11;
            canWithdraw = shipyard.CanWithdrawStackCurrency((console, null), actor);
            balanceAfterCheck = account.Balances[currency];
            entities.EventBus.RaiseLocalEvent(console, new ShipyardConsoleWithdrawMessage
            {
                Actor = actor,
                UiKey = ShipyardConsoleUiKey.Key,
            });
            if (expectedAmount == balance)
                shipyard.TryWithdrawStackCurrency((console, null), actor);
        });

        await server.WaitAssertion(() =>
        {
            var total = 0;
            var count = 0;
            var query = entities.AllEntityQueryEnumerator<StackComponent, TransformComponent>();
            while (query.MoveNext(out _, out var stack, out var transform))
            {
                if (stack.StackTypeId != currency || transform.GridUid != map.Grid.Owner)
                    continue;
                total += stack.Count;
                count++;
            }

            var account = entities.GetComponent<ShipyardCurrencyAccountComponent>(station);
            Assert.Multiple(() =>
            {
                Assert.That(canWithdraw, Is.True);
                Assert.That(balanceAfterCheck, Is.EqualTo(balance));
                Assert.That(account.Balances[currency], Is.EqualTo(balance - expectedAmount));
                Assert.That(account.Balances["Doubloon"], Is.EqualTo(11));
                Assert.That(total, Is.EqualTo(expectedAmount));
                Assert.That(count, Is.EqualTo(1));
                if (!handsFull)
                {
                    var item = hands.GetActiveItem(actor);
                    Assert.That(item, Is.Not.Null);
                    Assert.That(entities.GetComponent<StackComponent>(item!.Value).Count, Is.EqualTo(expectedAmount));
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(false, "SalvageTicket", 50, false, false)]
    [TestCase(false, "Doubloon", 50, false, false)]
    [TestCase(true, null, 50, false, false)]
    [TestCase(true, "SalvageTicket", 0, false, false)]
    [TestCase(true, "SalvageTicket", 50, true, false)]
    [TestCase(true, "SalvageTicket", 50, false, true)]
    public async Task WithdrawalRejectsForbiddenOrUnavailableCurrency(
        bool allowed, string? currency, int balance, bool outOfRange, bool restricted)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var shipyard = entities.System<ShipyardSystem>();
        EntityUid station = default;
        EntityUid actor = default;
        var withdrawn = true;

        await server.WaitPost(() =>
        {
            station = entities.SpawnEntity("ShipyardTestStation", MapCoordinates.Nullspace);
            entities.System<StationSystem>().AddGridToStation(station, map.Grid);
            var console = entities.SpawnEntity(restricted
                ? "SunriseShipyardWithdrawalRestrictedConsole"
                : "ShipyardTestConsole", map.GridCoords);
            actor = entities.SpawnEntity("MobHuman", outOfRange
                ? new EntityCoordinates(map.Grid.Owner, new Vector2(30, 0))
                : map.GridCoords);
            var component = entities.GetComponent<ShipyardConsoleComponent>(console);
            component.CurrencyStackType = currency;
            component.AllowCurrencyWithdrawal = allowed;
            entities.AddComponent<ShipyardCurrencyAccountComponent>(station).Balances[currency ?? "SalvageTicket"] = balance;
            withdrawn = shipyard.TryWithdrawStackCurrency((console, null), actor);
            entities.EventBus.RaiseLocalEvent(console, new ShipyardConsoleWithdrawMessage
            {
                Actor = actor,
                UiKey = ShipyardConsoleUiKey.Key,
            });
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(withdrawn, Is.False);
            Assert.That(entities.GetComponent<ShipyardCurrencyAccountComponent>(station).Balances[currency ?? "SalvageTicket"], Is.EqualTo(balance));
            Assert.That(entities.System<SharedHandsSystem>().GetActiveItem(actor), Is.Null);
        });
        await pair.CleanReturnAsync();
    }
}
