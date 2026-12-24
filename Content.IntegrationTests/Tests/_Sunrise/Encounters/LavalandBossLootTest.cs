#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Shared._Sunrise.Weather;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Encounters;

/// <summary>
/// Что умеет добыча со стражей Лаваленда.
/// </summary>
public sealed class LavalandBossLootTest : SurfaceFixture
{
    private const string Holder = "SunriseLavalandBossLootTestHolder";
    private const string HierophantStaff = "SunriseHierophantStaff";
    private const string LavaStaff = "SunriseLavaStaff";
    private const string MeltedGround = "SunriseShortLivedLava";
    private const string Hide = "SunriseDrakeHide";
    private const string Cloak = "SunriseDrakeCloak";

    private const string Lava = "FloorLavaEntity";
    private const string Water = "FloorWaterEntity";
    private const string Window = "Window";
    private const string Knife = "KitchenKnife";
    private const string Human = "MobHuman";

    private static readonly EntProtoId AshStorm = "SunriseWeatherAshStorm";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Holder}
  parent: {Player}
  components:
  - type: Actions
";

    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly SharedActionsSystem _actions = default!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interaction = default!;
    [SidedDependency(Side.Server)] private readonly WeatherProtectionSystem _weatherProtection = default!;

    [Test]
    public async Task HierophantStaffLeapsOnlyWhereTheWayIsClear()
    {
        await SpawnAtPosition(Window, At(0, 2));
        await Server.WaitRunTicks(2);

        await Server.WaitAssertion(() =>
        {
            var (holder, leap) = TakeItem(HierophantStaff, "SunriseActionHierophantBlink");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_actions.ValidateWorldTarget(holder, At(0, 4), leap), Is.False, "Behind the window");
                Assert.That(_actions.ValidateWorldTarget(holder, At(6, 0), leap), Is.False, "Too far away");
            }

            Use(holder, leap, 4, 0);
            Assert.That(GetTile(holder), Is.EqualTo(new Vector2i(4, 0)));
        });
    }

    [Test]
    public async Task LavaStaffFreezesLavaButNotWater()
    {
        await Server.WaitAssertion(() =>
        {
            for (var x = 4; x <= 7; x++)
            {
                SSpawnAtPosition(Lava, At(x, 0));
            }

            SSpawnAtPosition(Water, At(5, 1));

            var (holder, freeze) = TakeItem(LavaStaff, "SunriseActionLavaStaffCool");
            Use(holder, freeze, 5, 0);
        });

        await RunServer(1);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Find(Lava).Select(GetTile), Is.EqualTo(new[] { new Vector2i(7, 0) }), "Outside the patch");
                Assert.That(Find(Water), Has.Count.EqualTo(1));
            }
        });
    }

    [Test]
    public async Task LavaStaffMeltsTheGroundWithAWarningAndNotForever()
    {
        await Server.WaitAssertion(() =>
        {
            var (holder, melt) = TakeItem(LavaStaff, "SunriseActionLavaStaffMelt");
            Use(holder, melt, 5, 0);
        });

        await RunServer(1);
        await Server.WaitAssertion(() => Assert.That(Find(MeltedGround), Is.Empty, "Only cracks so far"));

        await RunServer(1);
        await Server.WaitAssertion(() => Assert.That(Find(MeltedGround), Has.Count.EqualTo(9)));

        await RunServer(10);
        await Server.WaitAssertion(() => Assert.That(Find(MeltedGround), Is.Empty));
    }

    [Test]
    public async Task HideIsCutIntoACloakThatStopsTheAshStorm()
    {
        await Server.WaitAssertion(() =>
        {
            var tailor = SSpawnAtPosition(Player, At(0, 0));
            var knife = SSpawnAtPosition(Knife, At(0, 0));
            var hide = SSpawnAtPosition(Hide, At(1, 0));
            Assert.That(_hands.TryPickupAnyHand(tailor, knife), Is.True);
            Assert.That(_interaction.InteractUsing(tailor, knife, hide, At(1, 0)), Is.True);
        });

        await RunServer(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Find(Hide), Is.Empty);

            var cloak = Find(Cloak).Single();
            var human = SSpawnAtPosition(Human, SComp<TransformComponent>(cloak).Coordinates);
            Assert.That(_inventory.TryEquip(human, cloak, "neck", silent: true), Is.True);
            Assert.That(_weatherProtection.GetCoefficient(human, AshStorm), Is.Zero);
        });
    }

    /// <summary>
    /// Игрок с вещью в руке и действие, которое она ему даёт.
    /// </summary>
    private (EntityUid Holder, Entity<WorldTargetActionComponent> Action) TakeItem(string item, string action)
    {
        var holder = SSpawnAtPosition(Holder, At(0, 0));
        Assert.That(_hands.TryPickupAnyHand(holder, SSpawnAtPosition(item, At(0, 0))), Is.True);

        var granted = _actions.GetActions(holder)
            .Single(x => SComp<MetaDataComponent>(x).EntityPrototype?.ID == action);
        return (holder, SEntity<WorldTargetActionComponent>(granted));
    }

    private void Use(EntityUid user, Entity<WorldTargetActionComponent> action, int x, int y)
    {
        Assert.That(_actions.ValidateWorldTarget(user, At(x, y), action), Is.True);

        _actions.SetEventTarget(action, SSpawnAtPosition(null, At(x, y)));
        _actions.PerformAction(user, SEntity<ActionComponent>(action), predicted: false);
    }
}
