using System;
using System.Numerics;
using Content.Server._Sunrise.Mech;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared._Sunrise.Mech;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.Mech.Components;
using Content.Shared.Vehicle.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.Mech;

[TestFixture]
public sealed class MechConversionTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: mechConversion
          id: SunriseTestMechConversion
          operatorWhitelist:
            components: [HumanoidProfile]
          blacklist:
            components: [ClockworkMechProtection]
          repairFraction: 0.25
          emag: false
          clearAccess: false
          unlockEquipment: false
        """;

    /// <summary>Обращение давно созданного меха запускает клиентскую анимацию, а повторный ремонт её не повторяет.</summary>
    [Test]
    public async Task ClockworkMechConversionAnimationStartsAtConversionOnlyOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var originalBody = pair.Player!.AttachedEntity;
        var appearance = server.System<SharedAppearanceSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        EntityUid mech = default;
        NetEntity netMech = default;
        TimeSpan convertedAt = default;
        EntityUid conversionEffect = default;

        int CountConversionEffects()
        {
            var count = 0;
            var query = client.EntMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var metadata, out var transform))
            {
                if (metadata.EntityPrototype?.ID != "SunriseClockworkMechConvertEffect" ||
                    transform.ParentUid != client.EntMan.GetEntity(netMech))
                    continue;
                conversionEffect = uid;
                count++;
            }
            return count;
        }

        try
        {
            await server.WaitPost(() =>
            {
                SunriseTestHelpers.EnsureFloor(server.System<SharedMapSystem>(),
                    server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 3, "Plating");
                var observer = em.SpawnEntity("MobHuman", map.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player, observer);
                mech = em.SpawnEntity("MechRipley", map.GridCoords.Offset(new Vector2(1, 0)));
                netMech = em.GetNetEntity(mech);
            });
            // Время создания уже слишком старое для короткого окна воспроизведения конверсии.
            await pair.RunSeconds(1);
            await client.WaitAssertion(() => Assert.That(CountConversionEffects(), Is.Zero));

            await server.WaitPost(() =>
            {
                convertedAt = timing.CurTime;
                server.System<SharedEntityEffectsSystem>().TryApplyEffect(mech,
                    new SunriseConvertMech { Conversion = "SunriseClockworkMechConversion" });
            });
            await pair.RunSeconds(0.2f);
            await client.WaitAssertion(() =>
            {
                Assert.That(client.EntMan.HasComponent<ClockworkMechComponent>(client.EntMan.GetEntity(netMech)), Is.True);
                Assert.That(CountConversionEffects(), Is.EqualTo(1));
                Assert.That(client.System<AnimationPlayerSystem>()
                    .HasRunningAnimation(conversionEffect, "SunriseClockworkMechConversion"), Is.True);
            });
            await client.WaitPost(() => client.System<AnimationPlayerSystem>().FrameUpdate(0.1f));
            await client.WaitAssertion(() =>
                Assert.That(client.EntMan.GetComponent<SpriteComponent>(conversionEffect).Color.A, Is.GreaterThan(0)));
            await server.WaitAssertion(() =>
            {
                Assert.That(appearance.TryGetData<TimeSpan>(mech, ClockworkMechVisuals.ConversionTime, out var timestamp), Is.True);
                Assert.That(timestamp, Is.EqualTo(convertedAt));
            });

            await pair.RunSeconds(1.5f);
            await client.WaitAssertion(() => Assert.That(CountConversionEffects(), Is.Zero));

            await server.WaitPost(() =>
                server.System<SharedEntityEffectsSystem>().TryApplyEffect(mech,
                    new SunriseConvertMech { Conversion = "SunriseClockworkMechConversion" }));
            await pair.RunSeconds(0.2f);
            await client.WaitAssertion(() => Assert.That(CountConversionEffects(), Is.Zero));
            await server.WaitAssertion(() =>
            {
                Assert.That(appearance.TryGetData<TimeSpan>(mech, ClockworkMechVisuals.ConversionTime, out var timestamp), Is.True);
                Assert.That(timestamp, Is.EqualTo(convertedAt));
            });
        }
        finally
        {
            await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player,
                originalBody is { } uid && em.EntityExists(uid) ? uid : null));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Профиль обращения меха работает без культа и сохраняет допущенного пилота, урон и защиту из чёрного списка.</summary>
    [Test]
    public async Task GenericMechConversionProfilePreservesOperatorDamageAndBlacklist()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var vehicles = server.System<VehicleSystem>();
        var damage = server.System<DamageableSystem>();
        var effects = server.System<SharedEntityEffectsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid mech = default, protectedMech = default, pilot = default;
        MechComponent data = default!;
        DamageableComponent damageable = default!;
        var entered = false;
        FixedPoint2 damageAfterConvert = default;
        FixedPoint2 damageAfterRepair = default;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 3, "Plating");
            mech = em.SpawnEntity("MechRipley", map.GridCoords);
            protectedMech = em.SpawnEntity("MechHonker", map.GridCoords);
            pilot = em.SpawnEntity("MobHuman", map.GridCoords);
            entered = vehicles.TryEnter(mech, pilot);
            data = em.GetComponent<MechComponent>(mech);
            damageable = em.GetComponent<DamageableComponent>(mech);
            damage.SetDamage((mech, damageable), new DamageSpecifier { DamageDict = { ["Blunt"] = data.MaxIntegrity * 0.75f } });

            var effect = new SunriseConvertMech { Conversion = "SunriseTestMechConversion" };
            effects.TryApplyEffect(mech, effect);
            damageAfterConvert = damage.GetPositiveDamage((mech, damageable)).GetTotal();
            effects.TryApplyEffect(mech, effect);
            damageAfterRepair = damage.GetPositiveDamage((mech, damageable)).GetTotal();
            effects.TryApplyEffect(protectedMech, effect);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entered, Is.True);
            Assert.That(em.GetComponent<ConvertedMechComponent>(mech).Profile.Id, Is.EqualTo("SunriseTestMechConversion"));
            Assert.That(em.HasComponent<ClockworkMechComponent>(mech), Is.False);
            Assert.That(vehicles.TryGetOperator(mech, out var currentPilot), Is.True);
            Assert.That(currentPilot!.Value.Owner, Is.EqualTo(pilot));
            Assert.That(damageAfterConvert, Is.EqualTo(data.MaxIntegrity * 0.75f));
            Assert.That(damageAfterRepair, Is.EqualTo(data.MaxIntegrity * 0.5f));
            Assert.That(em.HasComponent<ConvertedMechComponent>(protectedMech), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("MechRipley", 2f)]
    [TestCase("MechDurand", 4f)]
    [TestCase("MechGygaxSyndieBattery", 2f)]
    [TestCase("MechRoverSyndie", 0.1f)]
    public async Task MechPilotSleepAndReentry(string prototype, float seconds)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var vehicle = server.System<VehicleSystem>();
        var status = server.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>();
        var conversion = server.System<MechConversionSystem>();
        var map = await pair.CreateTestMap();
        EntityUid mech = default, pilot = default, cultist = default;
        var entered = false;
        var converted = false;
        var wokeEarly = true;
        var nonCultistReentered = true;
        var cultistEntered = false;

        await server.WaitPost(() =>
        {
            mech = em.SpawnEntity(prototype, map.GridCoords);
            pilot = em.SpawnEntity("MobHuman", map.GridCoords);
            entered = vehicle.TryEnter(mech, pilot);
            converted = conversion.TryConvert(mech, "SunriseClockworkMechConversion");
            wokeEarly = server.System<SleepingSystem>().TryWaking(pilot);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entered, Is.True);
            Assert.That(converted, Is.True);
            Assert.That(vehicle.TryGetOperator(mech, out _), Is.False);
            Assert.That(status.TryEffectsWithComp<ForcedSleepingStatusEffectComponent>(pilot, out _), Is.True);
            Assert.That(em.HasComponent<SleepingComponent>(pilot), Is.True);
            Assert.That(wokeEarly, Is.False);
        });

        if (seconds > 0.5f)
        {
            await pair.RunSeconds(seconds - 0.4f);
            await server.WaitAssertion(() =>
                Assert.That(status.TryEffectsWithComp<ForcedSleepingStatusEffectComponent>(pilot, out _), Is.True));
        }

        await pair.RunSeconds(0.8f);

        await server.WaitAssertion(() =>
            Assert.That(status.TryEffectsWithComp<ForcedSleepingStatusEffectComponent>(pilot, out _), Is.False));

        await server.WaitPost(() =>
        {
            if (em.HasComponent<SleepingComponent>(pilot))
                server.System<SleepingSystem>().TryWaking(pilot);
            nonCultistReentered = vehicle.TryEnter(mech, pilot);
            cultist = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<ClockworkCultistComponent>(cultist);
            cultistEntered = vehicle.TryEnter(mech, cultist);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<SleepingComponent>(pilot), Is.False);
            Assert.That(nonCultistReentered, Is.False);
            Assert.That(cultistEntered, Is.True);
            Assert.That(status.TryEffectsWithComp<ForcedSleepingStatusEffectComponent>(cultist, out _), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
