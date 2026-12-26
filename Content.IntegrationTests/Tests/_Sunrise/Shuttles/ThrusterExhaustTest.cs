using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Damage.Components;
using Content.Shared._Sunrise.BlockedTool;
using Content.Shared.Construction.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Sunrise.Shuttles;

#pragma warning disable RA0002
[TestFixture]
public sealed class ThrusterExhaustTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task PirateGyroscopeCannotBeToggledOrDismantled()
    {
        var map = await Pair.CreateTestMap();
        EntityUid gyro = default;
        await Server.WaitPost(() => gyro = SEntMan.SpawnEntity("SunriseGyroscopePirate", map.GridCoords));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ThrusterComponent>(gyro).CanToggle, Is.False);
            Assert.That(SEntMan.GetComponent<AnchorableComponent>(gyro).Flags, Is.EqualTo(AnchorableFlags.Anchorable));
            Assert.That(SEntMan.HasComponent<BlockedToolComponent>(gyro), Is.True);
        });
    }
    [Test]
    public async Task ExhaustDamagesOnlyIntersectingStructuresWhileEngineIsFiring()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<ThrusterSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();
        EntityUid thruster = default;
        EntityUid inside = default;
        EntityUid outside = default;

        await Server.WaitPost(() =>
        {
            var center = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            thruster = SEntMan.SpawnEntity("Thruster", center);
            inside = SEntMan.SpawnEntity("WallSolid", center.Offset(Vector2.UnitY));
            outside = SEntMan.SpawnEntity("WallSolid", center.Offset(new Vector2(2, 1)));
            var component = SEntMan.GetComponent<ThrusterComponent>(thruster);
            system.EnableThruster(thruster, component);
            component.Firing = false;
            component.NextFire = timing.CurTime;
            system.Update(0f);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DamageableComponent>(inside).TotalDamage.Float(), Is.Zero);
            Assert.That(SEntMan.GetComponent<DamageableComponent>(outside).TotalDamage.Float(), Is.Zero);
        });

        await Server.WaitPost(() =>
        {
            var component = SEntMan.GetComponent<ThrusterComponent>(thruster);
            component.Firing = true;
            component.NextFire = timing.CurTime;
            system.Update(0f);
        });

        float damage = 0;
        await Server.WaitAssertion(() =>
        {
            damage = SEntMan.GetComponent<DamageableComponent>(inside).TotalDamage.Float();
            Assert.That(damage, Is.GreaterThan(0));
            Assert.That(SEntMan.GetComponent<DamageableComponent>(outside).TotalDamage.Float(), Is.Zero);
        });

        await Server.WaitPost(() =>
        {
            var component = SEntMan.GetComponent<ThrusterComponent>(thruster);
            system.DisableThruster(thruster, component);
            component.NextFire = timing.CurTime;
            system.Update(0f);
        });

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<DamageableComponent>(inside).TotalDamage.Float(), Is.EqualTo(damage)));
    }
}
#pragma warning restore RA0002