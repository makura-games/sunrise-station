#nullable enable
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit.Systems;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Modsuits;

/// <summary>
/// Общая основа тестов модульных костюмов: игрок-человек, который может дышать, и помощники для надевания костюма.
/// </summary>
public abstract class ModsuitTestBase : InteractionTest
{
    protected const string BackSlot = "back";

    /// <summary>
    /// Стандартный костюм с ядром, который герметизируется без задержек.
    /// </summary>
    protected const string TestSuit = "ModsuitTestSuit";

    [TestPrototypes]
    private const string SuitPrototypes = @"
- type: entity
  parent: [ SunriseModsuitCoreSlotHigh, SunriseModsuitStandard ]
  id: ModsuitTestSuit
  components:
  - type: Modsuit
    maxComplexity: 10
    sealDelay: 0
";

    [SidedDependency(Side.Server)] protected readonly InventorySystem Inventory = null!;
    [SidedDependency(Side.Server)] protected readonly SharedModsuitSystem Modsuit = null!;

    protected override string PlayerPrototype => "MobHuman";

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await AddAtmosphere();
        await AddGravity();
    }

    /// <summary>
    /// Надевает костюм на игрока.
    /// </summary>
    protected async Task<Entity<ModsuitComponent>> EquipSuit(string prototype = TestSuit)
    {
        Entity<ModsuitComponent> suit = default;

        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnEntity(prototype, SEntMan.GetCoordinates(PlayerCoords));
            suit = SEntity<ModsuitComponent>(uid);
            Assert.That(Inventory.TryEquip(SPlayer, uid, BackSlot, force: true), $"{prototype} does not fit the back slot.");
        });

        await RunTicks(5);
        return suit;
    }

    /// <summary>
    /// Включает костюм и ждёт, пока он загерметизируется.
    /// </summary>
    protected async Task Activate(Entity<ModsuitComponent> suit)
    {
        await Server.WaitAssertion(() =>
            Assert.That(Modsuit.TryToggleActive(suit, SPlayer), $"{SToPrettyString(suit)} refused to activate."));
        await WaitForState(suit, ModsuitState.Active);
    }

    /// <summary>
    /// Ждёт, пока костюм придёт в нужное состояние, и даёт клиенту время его получить.
    /// </summary>
    protected async Task WaitForState(Entity<ModsuitComponent> suit, ModsuitState state, int maxTicks = 300)
    {
        for (var tick = 0; tick < maxTicks && suit.Comp.State != state; tick++)
        {
            await RunTicks(1);
        }

        Assert.That(suit.Comp.State, Is.EqualTo(state), $"{SToPrettyString(suit)} did not reach the expected state.");
        await RunTicks(5);
    }

    /// <summary>
    /// Создаёт модуль и ставит его в костюм в обход правил установки.
    /// </summary>
    protected async Task<Entity<ModsuitModuleComponent>> InsertModule(Entity<ModsuitComponent> suit, string prototype)
    {
        Entity<ModsuitModuleComponent> module = default;

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TrySpawnInContainer(prototype, suit, ModsuitComponent.ModuleContainerId, out var uid));
            module = SEntity<ModsuitModuleComponent>(uid!.Value);
        });

        await RunTicks(5);
        return module;
    }
}
