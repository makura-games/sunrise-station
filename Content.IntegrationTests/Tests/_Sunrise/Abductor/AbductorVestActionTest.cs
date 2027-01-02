using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Actions.Components;
using Content.Shared.Actions;
using Content.Shared._Sunrise.Antags.Abductor;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Content.Shared.Starlight.ItemSwitch;
using Content.Shared.Interaction;
using Content.Shared.Damage.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Abductor;

[TestFixture]
public sealed class AbductorVestActionTest : InteractionTest
{
    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly SharedItemSwitchSystem _switch = default!;
    [SidedDependency(Side.Server)] private readonly SharedSolutionContainerSystem _solutions = default!;
    [SidedDependency(Side.Server)] private readonly SharedActionsSystem _actions = default!;
    protected override string PlayerPrototype => "MobAbductorAgent";

    [Test]
    public async Task LinkedAgentAndScientistCanChangeVestModeFromConsole()
    {
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var console = SSpawnAtPosition("AbductorConsole", coords);
            var scientist = SSpawnAtPosition("MobAbductorScientist", coords);
            var agent = SSpawnAtPosition("MobAbductorAgent", coords);
            Assert.That(_inventory.TryGetSlotEntity(agent, "outerClothing", out var armor), Is.True);
            var link = new AfterInteractEvent(scientist, armor!.Value, console, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(armor.Value, link);
            var component = SEntMan.GetComponent<AbductorVestComponent>(armor.Value);
            var combat = new AbductorVestModeChangeBuiMsg { Actor = agent, UiKey = AbductorConsoleUIKey.Key, Mode = AbductorArmorModeType.Combat };
            SEntMan.EventBus.RaiseLocalEvent(console, combat);
            Assert.That(component.CurrentState, Is.EqualTo(AbductorArmorModeType.Combat));
            Assert.That(SEntMan.GetComponent<StaminaResistanceComponent>(armor.Value).DamageCoefficient, Is.EqualTo(0.5f));
            Assert.That(SEntMan.HasComponent<FireProtectionComponent>(armor.Value), Is.True);
            var actionId = SEntMan.GetComponent<ToggleClothingComponent>(armor.Value).ActionEntity;
            Assert.That(SEntMan.GetComponent<ActionComponent>(actionId!.Value).UseDelay, Is.EqualTo(TimeSpan.FromSeconds(30)));
            var outsider = SSpawnAtPosition("MobHuman", coords);
            var rejected = new AbductorVestModeChangeBuiMsg { Actor = outsider, UiKey = AbductorConsoleUIKey.Key, Mode = AbductorArmorModeType.Stealth };
            SEntMan.EventBus.RaiseLocalEvent(console, rejected);
            Assert.That(component.CurrentState, Is.EqualTo(AbductorArmorModeType.Combat));
            var stealth = new AbductorVestModeChangeBuiMsg { Actor = scientist, UiKey = AbductorConsoleUIKey.Key, Mode = AbductorArmorModeType.Stealth };
            SEntMan.EventBus.RaiseLocalEvent(console, stealth);
            Assert.That(component.CurrentState, Is.EqualTo(AbductorArmorModeType.Stealth));
        });
    }

    [Test]
    public async Task StealthRequiresSelectedAppearance()
    {
        await Server.WaitPost(() =>
        {
            Assert.That(_inventory.TryGetSlotEntity(SPlayer, "outerClothing", out var armor), Is.True);
            var clothing = SEntMan.GetComponent<ToggleClothingComponent>(armor!.Value);
            var action = SEntMan.GetComponent<ActionComponent>(clothing.ActionEntity!.Value);
            _actions.PerformAction(SPlayer, (clothing.ActionEntity.Value, action));
            Assert.That(action.Toggled, Is.False);
            Assert.That(_switch.Switch(armor.Value, "combat"), Is.True);
            Assert.That(action.Toggled, Is.False);
        });
    }

    [Test]
    public async Task CombatModeGrantsAdrenalineAction()
    {
        await Server.WaitPost(() =>
        {
            Assert.That(_inventory.TryGetSlotEntity(SPlayer, "outerClothing", out var armor), Is.True);
            Assert.That(_switch.Switch(armor!.Value, "combat"), Is.True);
            var clothing = SEntMan.GetComponent<ToggleClothingComponent>(armor.Value);
            Assert.That(clothing.ActionEntity, Is.Not.Null);
            var action = SEntMan.GetComponent<ActionComponent>(clothing.ActionEntity!.Value);
            Assert.That(action.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(30)));
            Assert.That(action.CheckCanInteract, Is.False);
            Assert.That(action.CheckConsciousness, Is.False);
            Assert.That(_solutions.TryGetSolution(SPlayer, "bloodstream", out _, out var blood), Is.True);
            var before = blood!.Volume;
            Assert.That(action.AttachedEntity, Is.EqualTo(SPlayer));
            _actions.PerformAction(SPlayer, (clothing.ActionEntity.Value, action));
            Assert.That(blood.Volume, Is.GreaterThan(before));
            Assert.That(action.Cooldown, Is.Not.Null);
            Assert.That(_switch.Switch(armor.Value, "stealth"), Is.True);
            Assert.That(action.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(5)));
            Assert.That(action.Cooldown, Is.Not.Null);
        });
    }
}
