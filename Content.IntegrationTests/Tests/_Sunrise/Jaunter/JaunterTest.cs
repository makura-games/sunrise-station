#nullable enable
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.Jaunter;
using Content.Server._Sunrise.Planets.Components;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Jaunter;

/// <summary>
/// Прыжковый маяк: куда он выводит, кого забирает с собой и когда отказывается работать.
/// </summary>
[TestOf(typeof(JaunterSystem))]
public sealed class JaunterTest : PlanetGearFixture
{
    private const string Jaunter = "SunriseJaunter";
    private const string Portal = "SunriseJaunterPortal";
    private const string Exit = "SunriseJaunterExit";
    private const string Medbay = "DefaultStationBeaconMedbay";
    private const string Bar = "DefaultStationBeaconBar";
    private const string Brig = "DefaultStationBeaconBrig";
    private const string Wall = "WallSolid";
    private const string Body = "SunriseJaunterTestBody";
    private const string Animal = "SunriseJaunterTestAnimal";

    private const float RiftLifetime = 10f;

    /// <summary>
    /// Тайл планеты в пяти тайлах от корпуса.
    /// </summary>
    private static readonly Vector2i Outside = new(20, 12);

    // Животное отличается от лежащего рядом тела только тем, что им управляет сервер.
    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Body}
  components:
  - type: Physics
    bodyType: KinematicController
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeCircle
          radius: 0.35
        mask:
        - MobMask
        layer:
        - MobLayer

- type: entity
  parent: {Body}
  id: {Animal}
  components:
  - type: ActiveNPC
";

    [SidedDependency(Side.Server)] private readonly PullingSystem _pulling = default!;
    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interaction = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;

    [Test]
    public async Task RiftTakesPeopleToTheMedbay()
    {
        Entity<PlanetComponent> planet = default;
        EntityUid medbay = default;
        EntityUid user = default;
        EntityUid jaunter = default;
        EntityUid patient = default;
        EntityUid dragged = default;
        EntityUid body = default;
        EntityUid animal = default;
        var draggedTile = Outside + new Vector2i(2, 0);

        await Server.WaitAssertion(() =>
        {
            planet = StartPlanet(PlainStation, out var hull);

            // Бар ближе и найдётся первым, но раненому нужнее врач
            SSpawnAtPosition(Bar, OnTile(hull, new Vector2i(4, 2)));
            medbay = SSpawnAtPosition(Medbay, OnTile(hull, new Vector2i(0, 2)));

            user = SpawnHolder(OnTile(planet, Outside), Jaunter, out jaunter);
            patient = SSpawnAtPosition(Human, OnTile(planet, Outside + Vector2i.Right));
            dragged = SSpawnAtPosition(Human, OnTile(planet, draggedTile));
            body = SSpawnAtPosition(Body, OnTile(planet, Outside));
            animal = SSpawnAtPosition(Animal, OnTile(planet, Outside));

            Assert.That(_pulling.TryStartPull(user, patient), Is.True);
            Assert.That(_pulling.TryStartPull(patient, dragged), Is.True);
            _interaction.UseInHandInteraction(user, jaunter);
        });

        await Server.WaitRunTicks(10);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(IsAtMedbay(user), Is.True, "The user");
                Assert.That(IsAtMedbay(patient), Is.True, "The one the user was pulling");
                Assert.That(TileOf(dragged), Is.EqualTo(draggedTile), "The rest of the chain must stay outside");
                Assert.That(IsAtMedbay(body), Is.True, "A body right in the rift");
                Assert.That(IsAtMedbay(animal), Is.False, "Animals must not follow people to the station");

                Assert.That(SEntMan.Deleted(jaunter), Is.True, "The jaunter works only once");
                Assert.That(Find(planet, Portal), Has.Count.EqualTo(1));
                Assert.That(Find(planet, Exit), Has.Count.EqualTo(1));
            }
        });

        await Server.WaitRunTicks(Pair.SecondsToTicks(RiftLifetime));
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Find(planet, Portal), Is.Empty, "The rift must close by itself");
                Assert.That(Find(planet, Exit), Is.Empty, "The exit must close with the rift");
                Assert.That(IsAtMedbay(user), Is.True, "There is no way back");
            }
        });

        bool IsAtMedbay(EntityUid uid)
        {
            return (_transform.GetWorldPosition(uid) - _transform.GetWorldPosition(medbay)).Length() < 1.5f;
        }
    }

    [Test]
    public async Task RefusedJaunterIsNotSpent()
    {
        var space = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var planet = StartPlanet(PlainStation, out var hull);
            var medbay = SSpawnAtPosition(Medbay, OnTile(hull, new Vector2i(0, 2)));
            SSpawnAtPosition(Brig, OnTile(hull, new Vector2i(4, 2)));

            AssertRefused(space.GridCoords, "There is no station to return to");
            AssertRefused(OnTile(hull, new Vector2i(2, 2)), "On the station it would open any door");

            var wall = SSpawnAtPosition(Wall, OnTile(hull, new Vector2i(0, 2)));
            AssertRefused(OnTile(planet, Outside), "The medbay is walled up");

            SDeleteNow(wall);
            SDeleteNow(medbay);
            AssertRefused(OnTile(planet, Outside), "The brig is not a way out");
        });
    }

    private void AssertRefused(EntityCoordinates coordinates, string reason)
    {
        var user = SpawnHolder(coordinates, Jaunter, out var jaunter);
        _interaction.UseInHandInteraction(user, jaunter);

        Assert.That(SEntMan.IsQueuedForDeletion(jaunter), Is.False, reason);
    }
}
