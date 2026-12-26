using Content.IntegrationTests.Fixtures;
using Content.Server.VendingMachines;
using Content.Shared.VendingMachines;
using Content.Shared.VendingMachines.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.VendingMachines;

/// <summary>
/// Запись о товаре без прототипа не должна ронять обновление всех автоматов.
/// </summary>
[TestOf(typeof(VendingMachineSystem))]
public sealed class VendingEmptyEntryTest : GameTest
{
    private const string Machine = "SunriseVendingTestMachine";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: vendingMachineInventory
  id: SunriseVendingTestInventory
  startingInventory: {{}}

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

            Assert.DoesNotThrow(() => Server.System<VendingMachineSystem>().EjectRandom(uid, true));
        });
    }
}
