using System;
using Content.Server.Body.Components;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Body.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.TimeDilation;

[TestFixture]
public sealed class TimeDilationPhysiologyTest
{
    [Test]
    public async Task PhysiologyPreservesProgressThroughSlowdownAndStop()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var dilation = server.System<SharedTimeDilationSystem>();
        var stamina = server.System<SharedStaminaSystem>();
        var satiation = server.System<SatiationSystem>();
        var map = await pair.CreateTestMap();
        Entity<SatiationComponent> human = default;
        EntityUid source = default;
        TimeSpan checkpoint = default;
        (TimeSpan Breath, TimeSpan Blood, TimeSpan Heal, TimeSpan Stamina) deadlines = default;
        float hunger = default, thirst = default;

        (TimeSpan, TimeSpan, TimeSpan, TimeSpan) GetDeadlines() =>
            (entities.GetComponent<RespiratorComponent>(human).NextUpdate,
                entities.GetComponent<BloodstreamComponent>(human).NextUpdate,
                entities.GetComponent<PassiveDamageComponent>(human).NextDamage,
                entities.GetComponent<StaminaComponent>(human).NextUpdate);

        void AssertDeadlineShift(float expectedFraction)
        {
            var elapsed = timing.CurTime - checkpoint;
            var expected = elapsed.TotalSeconds * expectedFraction;
            var tolerance = timing.TickPeriod.TotalSeconds * 1.1;
            var (breath, blood, heal, recovery) = GetDeadlines();

            using (Assert.EnterMultipleScope())
            {
                Assert.That((breath - deadlines.Breath).TotalSeconds, Is.EqualTo(expected).Within(tolerance));
                Assert.That((blood - deadlines.Blood).TotalSeconds, Is.EqualTo(expected).Within(tolerance));
                Assert.That((heal - deadlines.Heal).TotalSeconds, Is.EqualTo(expected).Within(tolerance));
                Assert.That((recovery - deadlines.Stamina).TotalSeconds, Is.EqualTo(expected).Within(tolerance));
            }
        }

        await server.WaitPost(() =>
        {
            var uid = entities.SpawnEntity("MobHuman", map.GridCoords);
            human = (uid, entities.GetComponent<SatiationComponent>(uid));
            // Таймер лечения в этой проверке не сбрасывается от урона тестовой среды.
            entities.EnsureComponent<PassiveDamageComponent>(uid).IntervalHaltOnDamageTaken = TimeSpan.Zero;
            source = entities.SpawnEntity(null, map.GridCoords);
            stamina.TakeStaminaDamage(human, 30f);
            satiation.SetValue(human, SatiationSystem.Hunger, 160f);
            satiation.SetValue(human, SatiationSystem.Thirst, 320f);
            checkpoint = timing.CurTime;
            deadlines = GetDeadlines();
            dilation.Apply(human, source, checkpoint + TimeSpan.FromSeconds(20), new TimeDilationModifiers(1f, 1f, 1f, 0.5f));
        });

        await pair.RunSeconds(0.5f);
        await server.WaitAssertion(() => AssertDeadlineShift(0.5f));

        await server.WaitPost(() =>
            dilation.Apply(human, source, timing.CurTime + TimeSpan.FromSeconds(20), new TimeDilationModifiers(1f, 1f, 1f, 0f)));
        await pair.RunTicksSync(2);
        await server.WaitPost(() =>
        {
            checkpoint = timing.CurTime;
            deadlines = GetDeadlines();
            hunger = satiation.GetValueOrNull(human, SatiationSystem.Hunger)!.Value;
            thirst = satiation.GetValueOrNull(human, SatiationSystem.Thirst)!.Value;
        });

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            AssertDeadlineShift(1f);
            Assert.That(satiation.GetValueOrNull(human, SatiationSystem.Hunger), Is.EqualTo(hunger));
            Assert.That(satiation.GetValueOrNull(human, SatiationSystem.Thirst), Is.EqualTo(thirst));
        });

        await server.WaitPost(() =>
        {
            dilation.RemoveSource(human, source);
            checkpoint = timing.CurTime;
            deadlines = GetDeadlines();
        });
        await pair.RunSeconds(0.15f);
        await server.WaitAssertion(() =>
        {
            AssertDeadlineShift(0f);
            Assert.That(satiation.GetValueOrNull(human, SatiationSystem.Hunger), Is.LessThan(hunger));
            Assert.That(satiation.GetValueOrNull(human, SatiationSystem.Thirst), Is.LessThan(thirst));
        });

        await pair.CleanReturnAsync();
    }
}
