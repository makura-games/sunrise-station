using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Cargo.Systems;
using Content.Server.VendingMachines;
using Content.Shared.VendingMachines;
using Content.Shared.VendingMachines.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.VendingMachines;

/// <summary>
/// Запись о товаре без прототипа не должна ломать выдачу и цену автомата.
/// </summary>
[TestOf(typeof(VendingMachineSystem))]
public sealed class VendingEmptyEntryTest : GameTest
{
    private const string Machine = "SunriseVendingTestMachine";
    private const string Item = "SunriseVendingTestItem";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: vendingMachineInventory
  id: SunriseVendingTestInventory
  startingInventory:
    {Item}: 2

- type: entity
  id: {Item}

- type: entity
  id: {Machine}
  components:
  - type: VendingMachine
    pack: SunriseVendingTestInventory
  - type: VendingMachineEject
";

    [Test]
    public async Task EmptyEntryDoesNotThrow()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnEntity(Machine, map.GridCoords);
            var vending = SEntMan.GetComponent<VendingMachineComponent>(uid);
            vending.Inventory.Add("empty", new VendingMachineInventoryEntry(InventoryType.Regular, default, 1));

            var system = Server.System<VendingMachineSystem>();
            Assert.DoesNotThrow(() => system.EjectRandom(uid, true));
            Assert.DoesNotThrow(() => Server.System<PricingSystem>().GetPrice(uid));

            // Товаров два: один уже ожидает обычной выдачи, второй выпадает сразу, а пустая запись ничего не создаёт.
            var before = SEntMan.EntityCount;
            for (var i = 0; i < 3; i++)
            {
                system.EjectRandom(uid, false, forceEject: true);
            }

            Assert.That(SEntMan.EntityCount, Is.EqualTo(before + 1));
            Assert.That(system.GetAllInventory(uid).Select(e => e.ID.Id), Is.EqualTo(new[] { Item }));
        });
    }
}
