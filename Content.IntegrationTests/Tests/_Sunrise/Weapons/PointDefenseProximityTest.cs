using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.Weapons.PointDefense;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using System.Numerics;

namespace Content.IntegrationTests.Tests._Sunrise.Weapons;

/// <summary>Проверяет подрыв перехватчика и результат попадания.</summary>
[TestOf(typeof(SunriseProximityInterceptSystem))]
[NonParallelizable]
public sealed class PointDefenseProximityTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: TestProximityTarget
  parent: BaseBullet
  components:
  - type: SunrisePDTarget

- type: entity
  id: TestProximityHit
  parent: SunriseBulletArtilleryFrag
  components:
  - type: SunriseProximityIntercept
    radius: 2
    centerChance: 1
    edgeChance: 1
    detonateOnProximity: true

- type: entity
  id: TestProximityMiss
  parent: TestProximityHit
  components:
  - type: SunriseProximityIntercept
    centerChance: 0
    edgeChance: 0
";

    [TestCase("TestProximityHit", true)]
    [TestCase("TestProximityMiss", false)]
    public async Task ProximityAlwaysDetonatesInterceptor(string interceptorPrototype, bool targetDestroyed)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.SpawnEntity("TestProximityTarget", map.MapCoords);
            var interceptor = SEntMan.SpawnEntity(interceptorPrototype, map.MapCoords);
            var before = CountShrapnel();

            SEntMan.System<SunriseProximityInterceptSystem>().Update(0.1f);

            Assert.That(SEntMan.IsQueuedForDeletion(interceptor), Is.True);
            Assert.That(SEntMan.IsQueuedForDeletion(target), Is.EqualTo(targetDestroyed));
            Assert.That(CountShrapnel() - before, Is.EqualTo(16));
        });
    }

    [Test]
    public async Task DetectsCrossingBetweenTicks()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var targetStart = new MapCoordinates(map.MapCoords.Position + new Vector2(5, 0), map.MapCoords.MapId);
            var target = SEntMan.SpawnEntity("TestProximityTarget", targetStart);
            var start = new MapCoordinates(map.MapCoords.Position + new Vector2(-5, 0), map.MapCoords.MapId);
            var interceptor = SEntMan.SpawnEntity("TestProximityHit", start);
            var transform = SEntMan.System<SharedTransformSystem>();
            var system = SEntMan.System<SunriseProximityInterceptSystem>();
            system.Update(0.1f);
            Assert.That(SEntMan.IsQueuedForDeletion(target), Is.False);

            transform.SetWorldPosition(interceptor, map.MapCoords.Position + new Vector2(5, 0));
            transform.SetWorldPosition(target, map.MapCoords.Position + new Vector2(-5, 0));
            system.Update(0.1f);
            Assert.That(SEntMan.IsQueuedForDeletion(interceptor), Is.True);
            Assert.That(SEntMan.IsQueuedForDeletion(target), Is.True);
        });
    }

    private int CountShrapnel()
    {
        var count = 0;
        var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out _, out var metadata))
        {
            if (metadata.EntityPrototype?.ID == "BulletArtilleryShapnel")
                count++;
        }
        return count;
    }
}
