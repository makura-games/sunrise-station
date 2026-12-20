using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.TimeDilation;
using Content.Server.Atmos.Components;
using Content.Server.Mech.Systems;
using Content.Server.Weapons.Hitscan.Components;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Atmos.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Maps;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Vehicle.Systems;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Reflect;
using Robust.Client.GameObjects;
using Robust.Shared.Analyzers;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Sunrise.TimeDilation;

[TestFixture]
public sealed class TimeDilationHitscanTest
{
    [Test]
    public async Task SlowedBeamLoopsVisibleRsiFrames()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entities = client.EntMan;
        var visuals = client.System<TimeDilatedHitscanVisualSystem>();
        var sprites = client.System<SpriteSystem>();
        EntityUid uid = default;
        TimeDilatedHitscanComponent pulse = default!;

        await client.WaitPost(() =>
        {
            uid = entities.Spawn("SunriseTimeDilatedHitscanPulse");
            pulse = entities.GetComponent<TimeDilatedHitscanComponent>(uid);
            pulse.Sprite = new SpriteSpecifier.Rsi(new ResPath("Objects/Weapons/Guns/Projectiles/projectiles.rsi"), "beam");
            pulse.TimeScale = 0.04f;

            AfterAutoHandleStateEvent state = default;
            entities.EventBus.RaiseComponentEvent(uid, pulse, ref state);
        });

        await client.WaitAssertion(() =>
        {
            Assert.That(sprites.TryGetLayer(uid, 0, out var layer, false), Is.True);
            Assert.That(layer!.AutoAnimated, Is.False);
        });

        var sawDifferentFrame = false;
        var currentFrame = 0;
        for (var i = 0; i < 80; i++)
        {
            var firstFrame = -1;
            await client.WaitPost(() =>
            {
                sprites.TryGetLayer(uid, 0, out var layer, false);
                firstFrame = layer!.AnimationFrame;
                visuals.FrameUpdate(0.025f);
            });
            await client.WaitAssertion(() =>
            {
                sprites.TryGetLayer(uid, 0, out var layer, false);
                Assert.That(layer!.AnimationFrame, Is.InRange(1, 4));
                sawDifferentFrame |= layer.AnimationFrame != firstFrame;
                currentFrame = layer.AnimationFrame;
            });
        }

        await client.WaitPost(() =>
        {
            pulse.TimeScale = 0f;
            visuals.FrameUpdate(1f);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(sawDifferentFrame, Is.True);
            sprites.TryGetLayer(uid, 0, out var layer, false);
            Assert.That(layer!.AnimationFrame, Is.EqualTo(currentFrame));
        });

        await client.WaitPost(() => entities.DeleteEntity(uid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ImmolationBeamOutlivesPredictedAmmoAndIgnitesTarget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var guns = server.System<GunSystem>();
        var damage = server.System<DamageableSystem>();
        EntityUid dome = default, target = default, pulse = default, payload = default, gun = default;
        var shot = false;
        var entered = false;

        await server.WaitPost(() =>
        {
            var center = map.GridCoords;
            SunriseTestHelpers.EnsureFloor(
                server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(),
                map.Grid,
                center,
                7);
            var mech = em.SpawnEntity("MechGygaxBattery", center.Offset(-4f * Vector2.UnitX));
            gun = em.SpawnEntity("WeaponMechCombatImmolationGun", center.Offset(-4f * Vector2.UnitX));
            var pilot = em.SpawnEntity("MobHuman", center.Offset(new Vector2(-4f, 1f)));
            server.System<MechSystem>().InsertEquipment(mech, gun);
            entered = server.System<VehicleSystem>().TryEnter(mech, pilot);

            dome = em.SpawnEntity(null, center);
            var field = em.AddComponent<TimeDilationFieldComponent>(dome);
            field.Radius = 2f;
            field.ProjectileSpeedMultiplier = 0f;
            var targetCoords = center.Offset(3f * Vector2.UnitX);
            target = em.SpawnEntity("MobHuman", targetCoords);
            // Разгерметизация тестовой карты также наносит Heat.
            em.RemoveComponent<BarotraumaComponent>(target);

            shot = guns.AttemptShoot(pilot, (gun, em.GetComponent<GunComponent>(gun)), targetCoords, target);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entered, Is.True);
            Assert.That(shot, Is.True);
            Assert.That(em.GetComponent<MechEquipmentComponent>(gun).EquipmentOwner, Is.Not.Null);
            var query = em.EntityQueryEnumerator<TimeDilatedHitscanComponent>();
            Assert.That(query.MoveNext(out pulse, out var state), Is.True);
            Assert.That(state!.TimeScale, Is.Zero);
        });

        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(pulse), Is.True);
            var heat = damage.GetPositiveDamage((target, em.GetComponent<DamageableComponent>(target))).DamageDict
                .TryGetValue("Heat", out var value)
                ? value.Float()
                : 0f;
            Assert.That(heat, Is.Zero);
            var effects = em.AllEntityQueryEnumerator<HitscanIgniteComponent>();
            Assert.That(effects.MoveNext(out payload, out _), Is.True);
        });

        await server.WaitPost(() =>
        {
            // Убираем случайность штатного эффекта поджога для проверки отложенного попадания.
            em.GetComponent<HitscanIgniteComponent>(payload).IgniteChance = 1f;
            em.DeleteEntity(dome);
        });

        await pair.RunSeconds(0.1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(pulse), Is.False);
            Assert.That(em.EntityExists(payload), Is.False);
            Assert.That(
                damage.GetPositiveDamage((target, em.GetComponent<DamageableComponent>(target))).DamageDict["Heat"].Float(),
                Is.GreaterThan(0f));
            Assert.That(em.GetComponent<FlammableComponent>(target).FireStacks, Is.GreaterThan(0f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReflectedHitscanKeepsOnlyUnspentRange()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var dilation = server.System<SharedTimeDilationSystem>();

        await server.WaitPost(() =>
        {
            var center = map.GridCoords;
            SunriseTestHelpers.EnsureFloor(
                server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(),
                map.Grid,
                center,
                5);
            var field = entities.AddComponent<TimeDilationFieldComponent>(entities.SpawnEntity(null, center));
            field.Radius = 8f;
            field.ProjectileSpeedMultiplier = 0.5f;

            var wall = entities.SpawnEntity("WallSolid", center.Offset(2f * Vector2.UnitX));
            var reflector = entities.AddComponent<ReflectComponent>(wall);
            reflector.ReflectProb = 1f;
            reflector.Spread = Angle.Zero;

            var gun = entities.SpawnEntity(null, center);
            var hitscan = entities.SpawnEntity("RedLaser", MapCoordinates.Nullspace);
            entities.GetComponent<HitscanBasicRaycastComponent>(hitscan).MaxDistance = 4f;
            var trace = new HitscanTraceEvent { FromCoordinates = center, ShotDirection = Vector2.UnitX, Gun = gun };
            entities.EventBus.RaiseLocalEvent(hitscan, ref trace);
            dilation.Update(1f);
        });

        await server.WaitAssertion(() =>
        {
            var reflected = entities.EntityQuery<TimeDilatedHitscanComponent>()
                .Single(pulse => !entities.IsQueuedForDeletion(pulse.Owner));
            Assert.That(reflected.RemainingDistance, Is.InRange(2f, 3f));
        });

        await pair.CleanReturnAsync();
    }
}
