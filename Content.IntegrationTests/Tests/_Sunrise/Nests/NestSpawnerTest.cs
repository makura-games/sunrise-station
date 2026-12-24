#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.Nests;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Nests;

/// <summary>
/// Когда и сколько мобов порождает гнездо.
/// </summary>
[TestOf(typeof(NestSpawnerSystem))]
public sealed class NestSpawnerTest : SurfaceFixture
{
    private const string Nest = "SunriseNestSpawnerTestNest";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Nest}
  components:
  - type: NestSpawner
    table:
      id: {Mob}
    maxAlive: 2
    interval: 1
    activationRange: 5
";

    [Test]
    public async Task NestWakesOnlyForLivingPlayers()
    {
        await AddPlayer(0, 2, Ghost);
        var dead = await AddPlayer(2, 0);
        var alive = await AddPlayer(10, 0);

        await Server.WaitPost(() =>
        {
            Damage(dead, LethalDamage);
            SSpawnAtPosition(Nest, At(0, 0));
        });

        await RunServer(3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Find(Mob), Is.Empty);
            MoveTo(alive, 4, 0);
        });

        await RunServer(1.5f);
        await Server.WaitAssertion(() => Assert.That(Find(Mob), Is.Not.Empty));
    }

    [Test]
    public async Task NestReplacesOnlyLostMobs()
    {
        List<EntityUid> lost = [];

        await AddPlayer(3, 0);
        await SpawnAtPosition(Nest, At(0, 0));

        // Без предела гнездо породило бы уже пятерых
        await RunServer(4.5f);
        await Server.WaitAssertion(() =>
        {
            lost = Find(Mob);
            Assert.That(lost, Has.Count.EqualTo(2));

            Damage(lost[0], LethalDamage);
            SDeleteNow(lost[1]);
        });

        await RunServer(3.5f);
        await Server.WaitAssertion(() => Assert.That(Find(Mob).Except(lost).Count(), Is.EqualTo(2)));
    }
}
