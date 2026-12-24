#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.IntegrationTests.Tests.Helpers;
using Content.Server._Sunrise.WaveDefense;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.WaveDefense;

/// <summary>
/// Размер и порядок волн, чем кончается оборона и кого считают её участником.
/// </summary>
[TestOf(typeof(WaveDefenseSystem))]
public sealed class WaveDefenseTest : SurfaceFixture
{
    private sealed class DefenseEndedListenerSystem : TestListenerSystem<WaveDefenseEndedEvent>;

    private const string Target = "SunriseWaveDefenseTestTarget";
    private const string Bullet = "BulletKinetic";

    private const string Defense = "SunriseWaveDefenseTest";

    // Первая волна появляется через полторы секунды, а если её не трогать, ещё через три с половиной приходит вторая.
    [TestPrototypes]
    private const string Prototypes = $@"
- type: waveDefense
  id: SunriseWaveDefenseTest
  mobs:
    id: {Mob}
  waves: 2
  mobsPerWave: 2
  extraPerDefender: 0.5
  maxAlive: 5
  startDelay: 1
  waveTimeout: 3
  minSpawnRange: 2
  maxSpawnRange: 3
  playerClearance: 0
  spawnEffect: SunriseEffectWaveSpawn
  spawnDelay: 0.5
  leash: 8
  participantRange: 4

- type: entity
  parent: {Mob}
  id: {Target}
  components:
  - type: TestListener
";

    [SidedDependency(Side.Server)] private readonly DefenseEndedListenerSystem _ended = default!;
    [SidedDependency(Side.Server)] private readonly SharedGunSystem _gun = default!;
    [SidedDependency(Side.Server)] private readonly WaveDefenseSystem _defense = default!;

    [TestCase(1, 2, 4)]
    [TestCase(3, 4, 5, Description = "Вторая волна упирается в предел живых мобов")]
    public async Task WavesGrowWithDefenders(int players, int firstWave, int bothWaves)
    {
        for (var i = 0; i < players; i++)
        {
            await AddPlayer(i - 1, 1);
        }

        var target = await StartDefense();

        await RunServer(2.2f);
        await Server.WaitAssertion(() => Assert.That(Find(Mob), Has.Count.EqualTo(firstWave)));

        // Мобов никто не бьёт, поэтому оборону двигает только срок волны
        await RunServer(4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Find(Mob), Has.Count.EqualTo(bothWaves));
            Assert.That(_ended.Count(target), Is.Zero);
        });

        await RunServer(3.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_ended.GetEvents(target).Single().Success, Is.True);
            Assert.That(Find(Mob), Has.Count.EqualTo(bothWaves), "The rest of the mobs must stay");
        });
    }

    [Test]
    public async Task LostMobsDoNotDelayTheNextWave()
    {
        await AddPlayer(1, 0);
        await AddPlayer(-1, 0);
        await StartDefense();

        await RunServer(2.2f);
        await Server.WaitAssertion(() =>
        {
            var wave = Find(Mob);
            Assert.That(wave, Has.Count.EqualTo(3));

            // Убит, удалён и уведён за поводок
            Damage(wave[0], LethalDamage);
            SDeleteNow(wave[1]);
            MoveTo(wave[2], 10, 0);
        });

        // Срок первой волны ещё не вышел
        await RunServer(1.8f);
        await Server.WaitAssertion(() => Assert.That(Find(Mob), Has.Count.EqualTo(2 + 3)));
    }

    [Test]
    public async Task DefenseWithoutLivingPlayersFails()
    {
        await AddPlayer(0, 1, Ghost);
        await AddPlayer(10, 0);
        var dead = await AddPlayer(1, 0);
        await Server.WaitPost(() => Damage(dead, LethalDamage));

        var target = await StartDefense();
        await RunServer(2.2f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_ended.GetEvents(target).Single().Success, Is.False);
            Assert.That(Find(Mob), Is.Empty);
        });
    }

    [Test]
    public async Task DefenseEndsWithItsTarget()
    {
        var target = await StartDefense();

        await Server.WaitAssertion(() =>
        {
            Assert.That(_defense.TryStart(target, Defense), Is.False, "It is already being defended");

            Damage(target, LethalDamage);
            Assert.That(_ended.GetEvents(target).Single().Success, Is.False);
            Assert.That(_defense.TryStart(target, Defense), Is.False, "It is dead");
        });
    }

    [Test]
    public async Task DefendersHelpedAndStayed()
    {
        var shooter = await AddPlayer(1, 0);
        var engineer = await AddPlayer(-1, 0);
        var idler = await AddPlayer(0, 1);
        var deserter = await AddPlayer(0, -1);
        var fallen = await AddPlayer(1, 1);

        var target = await StartDefense();
        await RunServer(2.2f);

        await Server.WaitPost(() =>
        {
            var mob = Find(Mob).First();
            Shoot(mob, shooter);
            Damage(mob, 5, deserter);
            Damage(mob, 5, fallen);

            // Урон по самой цели - не помощь, а вот починка считается
            Damage(target, 20, idler);
            Damage(target, -10, engineer);
        });
        await RunServer(0.3f);

        await Server.WaitAssertion(() =>
        {
            MoveTo(deserter, 6, 0);
            Damage(fallen, LethalDamage);
            _defense.Stop(target, true);

            Assert.That(_ended.GetEvents(target).Single().Defenders, Is.EquivalentTo(new[] { shooter, engineer }));
        });
    }

    private async Task<EntityUid> StartDefense()
    {
        var target = await SpawnAtPosition(Target, At(0, 0));
        await Server.WaitAssertion(() => Assert.That(_defense.TryStart(target, Defense), Is.True));
        return target;
    }

    /// <summary>
    /// Пускает пулю игрока в моба с внешней стороны, чтобы на пути к нему никого не оказалось.
    /// </summary>
    private void Shoot(EntityUid mob, EntityUid shooter)
    {
        var position = SComp<TransformComponent>(mob).LocalPosition;
        var direction = Vector2.Normalize(At(0, 0).Position - position);

        var bullet = SSpawnAtPosition(Bullet, new EntityCoordinates(Ground, position - direction * 0.8f));
        _gun.ShootProjectile(bullet, direction, Vector2.Zero, null, shooter);
    }
}
