using System;
using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects.StatusEffects;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.EntityEffects;

[TestFixture]
public sealed class ModifyStunTest
{
    /// <summary>Проверяет замену длительности оглушения без удаления обновляемого эффекта в конце тика.</summary>
    [Test]
    public async Task ModifyStunSetDurationTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var effects = server.System<SharedEntityEffectsSystem>();
        var status = server.System<StatusEffectsSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        EntityUid target = default;

        void SetStun(TimeSpan? duration)
        {
            effects.TryApplyEffects(target,
                [new SunriseModifyStun { Type = StatusEffectMetabolismType.Set, Time = duration }]);
        }

        await server.WaitPost(() =>
        {
            target = em.SpawnEntity("MobHuman", map.GridCoords);
            server.System<SharedStunSystem>().TryAddStunDuration(target, TimeSpan.FromSeconds(0.1));
            SetStun(null);
        });
        await pair.RunSeconds(0.25f);
        await server.WaitAssertion(() =>
        {
            Assert.That(status.TryGetStatusEffect(target, SharedStunSystem.StunId, out var stun), Is.True);
            Assert.That(em.GetComponent<StatusEffectComponent>(stun!.Value).EndEffectTime, Is.Null);
            Assert.That(em.HasComponent<StunnedComponent>(target), Is.True);
        });

        await server.WaitPost(() =>
        {
            SetStun(TimeSpan.FromSeconds(10));
            SetStun(TimeSpan.FromSeconds(0.5));
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(status.TryGetStatusEffect(target, SharedStunSystem.StunId, out var stun), Is.True);
            var remaining = em.GetComponent<StatusEffectComponent>(stun!.Value).EndEffectTime - timing.CurTime;
            Assert.That(remaining, Is.GreaterThan(TimeSpan.Zero).And.LessThan(TimeSpan.FromSeconds(1)));
            Assert.That(em.HasComponent<StunnedComponent>(target), Is.True);
        });
        await pair.RunSeconds(0.75f);
        await server.WaitAssertion(() =>
        {
            Assert.That(status.HasStatusEffect(target, SharedStunSystem.StunId), Is.False);
            Assert.That(em.HasComponent<StunnedComponent>(target), Is.False);
        });

        await server.WaitPost(() =>
        {
            SetStun(TimeSpan.FromSeconds(10));
            SetStun(TimeSpan.Zero);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(status.HasStatusEffect(target, SharedStunSystem.StunId), Is.False);
            Assert.That(em.HasComponent<StunnedComponent>(target), Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
