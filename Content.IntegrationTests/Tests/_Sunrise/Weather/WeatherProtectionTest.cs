#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Sunrise.Weather;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Weather;

/// <summary>
/// Как складывается защита от погоды и что о ней узнаёт игрок.
/// </summary>
[TestOf(typeof(WeatherProtectionSystem))]
public sealed class WeatherProtectionTest : GameTest
{
    private static readonly EntProtoId AshStorm = "SunriseWeatherAshStorm";
    private static readonly EntProtoId OtherWeather = "WeatherHail";
    private const string Mob = "SunriseWeatherProtectionTestMob";
    private const string ResistantMob = "SunriseWeatherProtectionTestResistantMob";
    private const string Suit = "SunriseWeatherProtectionTestSuit";
    private const string Helmet = "SunriseWeatherProtectionTestHelmet";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: SunriseWeatherProtectionTestMob
  components:
  - type: Inventory
  - type: ContainerContainer
  - type: MobState

- type: entity
  parent: SunriseWeatherProtectionTestMob
  id: SunriseWeatherProtectionTestResistantMob
  components:
  - type: WeatherProtection
    coefficients:
      SunriseWeatherAshStorm: 0.1

- type: entity
  id: SunriseWeatherProtectionTestSuit
  components:
  - type: Item
  - type: Clothing
    slots: [ outerClothing ]
  - type: WeatherProtection
    coefficients:
      SunriseWeatherAshStorm: 0.5

- type: entity
  id: SunriseWeatherProtectionTestHelmet
  components:
  - type: Item
  - type: Clothing
    slots: [ head ]
  - type: WeatherProtection
    coefficients:
      SunriseWeatherAshStorm: 0.4
";

    [SidedDependency(Side.Server)] private readonly ExamineSystemShared _examine = default!;
    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly WeatherProtectionSystem _protection = default!;

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task WornItemsMultiply()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var mob = SSpawnAtPosition(Mob, map.GridCoords);
            Assert.That(_protection.GetCoefficient(mob, AshStorm), Is.EqualTo(1f));

            Equip(mob, "pocket1", Helmet);
            Assert.That(
                _protection.GetCoefficient(mob, AshStorm),
                Is.EqualTo(1f),
                "A helmet in a pocket protected its owner");

            Equip(mob, "outerClothing", Suit);
            Assert.That(_protection.GetCoefficient(mob, AshStorm), Is.EqualTo(0.5f).Within(0.001f));

            Equip(mob, "head", Helmet);
            Assert.That(_protection.GetCoefficient(mob, AshStorm), Is.EqualTo(0.2f).Within(0.001f));
            Assert.That(_protection.GetCoefficient(mob, OtherWeather), Is.EqualTo(1f));

            var resistant = SSpawnAtPosition(ResistantMob, map.GridCoords);
            Equip(resistant, "outerClothing", Suit);
            Assert.That(_protection.GetCoefficient(resistant, AshStorm), Is.EqualTo(0.05f).Within(0.001f));
        });
    }

    [Test]
    public async Task ExamineNamesWeatherAndPercent()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var examiner = SSpawnAtPosition(Mob, map.GridCoords);
            var suit = SSpawnAtPosition(Suit, map.GridCoords);
            var resistant = SSpawnAtPosition(ResistantMob, map.GridCoords);
            Assert.That(
                _examine.GetExamineText(suit, examiner).ToString(),
                Does.Not.Contain("50%"),
                "There is no weather in space");

            // У планеты сеткой служит сама карта
            SEntMan.EnsureComponent<MapGridComponent>(map.MapUid);

            var text = _examine.GetExamineText(suit, examiner).ToString();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(text, Does.Contain("50%"));
                Assert.That(text, Does.Contain(SProtoMan.Index(AshStorm).Name));
                Assert.That(_examine.GetExamineText(resistant, examiner).ToString(), Does.Not.Contain("90%"));
            }
        });
    }

    private void Equip(EntityUid mob, string slot, EntProtoId item)
    {
        Assert.That(
            _inventory.SpawnItemInSlot(mob, slot, item, silent: true, force: true),
            Is.True,
            $"Could not put {item} into {slot}");
    }
}
