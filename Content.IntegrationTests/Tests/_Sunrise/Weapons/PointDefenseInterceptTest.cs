using Content.IntegrationTests.Fixtures;
using Content.Server.NPC.HTN;
using Content.Server._Sunrise.Weapons.PointDefense;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Weapons;

/// <summary>Проверяет штатную осколочную начинку при перехвате снарядов.</summary>
[TestOf(typeof(SunrisePointDefenseSystem))]
[NonParallelizable]
public sealed class PointDefenseInterceptTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task TarnyxShotDoesNotImmediatelyInterceptTarget()
    {
        var map = await Pair.CreateTestMap();
        EntityUid target = default;
        await Server.WaitPost(() =>
        {
            var turret = SEntMan.SpawnEntity("SunriseShuttleGunTarnyx", map.MapCoords);
            target = SEntMan.SpawnEntity("BulletRocket120mmMetla", map.MapCoords);
            var htn = SEntMan.GetComponent<HTNComponent>(turret);
            htn.Blackboard.SetValue("Target", target);

            var shot = new GunShotEvent(turret, []);
            SEntMan.EventBus.RaiseLocalEvent(turret, ref shot);
        });
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.EntityExists(target) && !SEntMan.IsQueuedForDeletion(target), Is.True));
    }

    [TestCase("SunriseBulletArtilleryFrag", "BulletArtilleryShapnel", 16)]
    [TestCase("BulletRocket120mmMetla", "BulletArtilleryShapnel", 16)]
    [TestCase("BulletGrenade120mmBlast", "BulletArtilleryShapnelShort", 28)]
    [TestCase("Bullet50mmRocketStarlight", "BulletArtilleryShapnelShort", 10)]
    public async Task InterceptCreatesOneShrapnelCloud(string targetPrototype, string shrapnelPrototype, int expectedCount)
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var turret = SEntMan.SpawnEntity("SunriseWeaponTurretPointDefense", map.MapCoords);
            var target = SEntMan.SpawnEntity(targetPrototype, map.MapCoords);
            var htn = SEntMan.GetComponent<HTNComponent>(turret);
            htn.Blackboard.SetValue("Target", target);

            var before = CountShrapnel(shrapnelPrototype);
            var shot = new GunShotEvent(turret, []);
            SEntMan.EventBus.RaiseLocalEvent(turret, ref shot);
            SEntMan.EventBus.RaiseLocalEvent(turret, ref shot);

            Assert.That(SEntMan.IsQueuedForDeletion(target), Is.True);
            Assert.That(CountShrapnel(shrapnelPrototype) - before, Is.EqualTo(expectedCount));
        });
    }

    private int CountShrapnel(string prototype)
    {
        var count = 0;
        var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out _, out var metadata))
        {
            if (metadata.EntityPrototype?.ID == prototype)
                count++;
        }

        return count;
    }
}
