#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.Nests;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Nests;

/// <summary>
/// Что происходит после разрушения гнезда: сундуки для игроков и провал на его месте.
/// </summary>
[TestOf(typeof(NestCollapseSystem))]
public sealed class NestCollapseTest : SurfaceFixture
{
    private const string Nest = "SunriseNecropolisNestGoliath";
    private const string Remains = "SunriseNecropolisNestRemains";
    private const string Chest = "SunriseNecropolisChest";
    private const string Lava = "FloorLavaEntity";
    private const string Wall = "WallSolid";
    private const string Cable = "CableApcExtension";

    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interaction = default!;
    [SidedDependency(Side.Server)] private readonly VehicleSystem _vehicle = default!;

    [Test]
    public async Task EveryPlayerTakesOneChest()
    {
        var first = await AddPlayer(1, 0);
        var second = await AddPlayer(-1, 0);

        await Server.WaitAssertion(() =>
        {
            Damage(SSpawnAtPosition(Nest, At(0, 0)), LethalDamage);
            var remains = Find(Remains).Single();

            _interaction.InteractionActivate(first, remains);
            var chest = Find(Chest).Single();
            Assert.That(SComp<PullableComponent>(chest).Puller, Is.EqualTo(first));

            _interaction.InteractionActivate(first, remains);
            Assert.That(Find(Chest), Has.Count.EqualTo(1), "One player must not get two chests");

            _interaction.InteractionActivate(second, remains);
            Assert.That(Find(Chest), Has.Count.EqualTo(2), "Everybody gets a chest of their own");
        });
    }

    [Test]
    public async Task DriverTakesOneChest()
    {
        var driver = await AddPlayer(1, 0);

        await Server.WaitAssertion(() =>
        {
            var remains = SSpawnAtPosition(Remains, At(0, 0));
            var vehicle = SSpawnAtPosition(Vehicle, At(1, 1));
            Assert.That(_vehicle.TryEnter(vehicle, driver), Is.True);

            _interaction.InteractionActivate(vehicle, remains);
            var chest = Find(Chest).Single();
            Assert.That(SComp<PullableComponent>(chest).Puller, Is.EqualTo(vehicle));

            Assert.That(_vehicle.TryExit(vehicle), Is.True);
            _interaction.InteractionActivate(driver, remains);
            Assert.That(Find(Chest), Has.Count.EqualTo(1), "The driver must not get another chest on foot");
        });
    }

    [Test]
    public async Task GroundFallsIntoLava()
    {
        var player = await AddPlayer(1, 0);
        var wall = await SpawnAtPosition(Wall, At(2, 2));
        var cable = await SpawnAtPosition(Cable, At(-1, 1));
        var remains = await SpawnAtPosition(Remains, At(0, 0));

        await RunServer(4.5f);
        await Server.WaitAssertion(() => Assert.That(Find(Lava), Is.Empty, "There must be time to run away"));

        await RunServer(1f);
        await Server.WaitAssertion(() =>
        {
            // Провал пять на пять, но землю под стеной она удержала
            var hole = new List<Vector2i>();
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    if ((x, y) != (2, 2))
                        hole.Add(new Vector2i(x, y));
                }
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Find(Lava).Select(GetTile), Is.EquivalentTo(hole));
                Assert.That(SEntMan.Deleted(wall), Is.False, "The wall must stand");
                Assert.That(SEntMan.Deleted(cable), Is.True, "The cable must fall with the ground");
                Assert.That(SEntMan.Deleted(remains), Is.True, "The remains must sink");
                Assert.That(SEntMan.Deleted(player), Is.False, "Lava burns players, but never deletes them");
            }
        });
    }
}
