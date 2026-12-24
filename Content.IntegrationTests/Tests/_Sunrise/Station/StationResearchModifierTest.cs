#nullable enable
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Station;
using Content.Server.Research.Systems;
using Content.Shared.Research.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Station;

/// <summary>
/// Что именно замедляет <see cref="StationResearchModifierComponent"/>.
/// </summary>
[TestOf(typeof(StationResearchModifierComponent))]
public sealed class StationResearchModifierTest : StationFixture
{
    private const string OrdinaryStation = "SunriseResearchModifierTestOrdinary";
    private const string SlowStation = "SunriseResearchModifierTestSlow";
    private const string ResearchServer = "SunriseResearchModifierTestServer";
    private const string Source = "SunriseResearchModifierTestSource";

    private const int Reward = 1000;

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: entity
  id: {OrdinaryStation}
  parent: BaseStation

- type: entity
  id: {SlowStation}
  parent: BaseStation
  components:
  - type: StationResearchModifier
    passivePoints: 0.5

- type: entity
  id: {ResearchServer}
  components:
  - type: ResearchServer

- type: entity
  id: {Source}
  components:
  - type: ResearchClient
  - type: ResearchPointSource
    pointspersecond: 10
    active: true
";

    [SidedDependency(Side.Server)] private readonly ResearchSystem _research = default!;

    [Test]
    [Description("The modifier halves what servers gather on their own, but not the points somebody has earned.")]
    public async Task OnlyPassivePointsAreSlowed()
    {
        Entity<ResearchServerComponent> ordinary = default;
        Entity<ResearchServerComponent> slow = default;

        await Server.WaitPost(() =>
        {
            ordinary = CreateLaboratory(OrdinaryStation);
            slow = CreateLaboratory(SlowStation);
        });

        await RunSeconds(3);

        await Server.WaitAssertion(() =>
        {
            var passive = ordinary.Comp!.Points;
            var slowPassive = slow.Comp!.Points;

            Assert.That(passive, Is.Positive);
            Assert.That(slowPassive * 2, Is.EqualTo(passive));

            _research.ModifyServerResearchPoints(ordinary, Reward);
            _research.ModifyServerResearchPoints(slow, Reward);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(ordinary.Comp.Points - passive, Is.EqualTo(Reward));
                Assert.That(slow.Comp.Points - slowPassive, Is.EqualTo(Reward));
            }
        });
    }

    /// <summary>
    /// Станция с сервером и источником очков, который подключается к серверу сам.
    /// </summary>
    private Entity<ResearchServerComponent> CreateLaboratory(string station)
    {
        var hull = CreateHull();
        CreateStation(station, hull);

        var server = Place(hull, ResearchServer, (1, 1));
        Place(hull, Source, (3, 3));
        return SEntity<ResearchServerComponent>(server);
    }
}
