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
    private static void SetStun(SharedEntityEffectsSystem effects, EntityUid target, TimeSpan? duration)
    {
        effects.TryApplyEffects(target,
            [new SunriseModifyStun { Type = StatusEffectMetabolismType.Set, Time = duration }]);
    }

    /// <summary>Проверяет перевод конечного оглушения в бессрочное без удаления в конце тика.</summary>
    [Test]
    public async Task SetNullConvertsFiniteStunToInfinite()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var effects = server.System<SharedEntityEffectsSystem>();
        var status = server.System<StatusEffectsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid target = default;

        await server.WaitPost(() =>
        {
            target = em.SpawnEntity("MobHuman", map.GridCoords);
            server.System<SharedStunSystem>().TryAddStunDuration(target, TimeSpan.FromSeconds(0.1));
            SetStun(effects, target, null);
        });

        await pair.RunSeconds(0.25f);

        await server.WaitAssertion(() =>
        {
            Assert.That(status.TryGetStatusEffect(target, SharedStunSystem.StunId, out var stun), Is.True);
            Assert.That(em.GetComponent<StatusEffectComponent>(stun!.Value).EndEffectTime, Is.Null);
            Assert.That(em.HasComponent<StunnedComponent>(target), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Проверяет сокращение длительного оглушения через Set и его своевременное истечение.</summary>
    [Test]
    public async Task SetFiniteShortensLongStunAndExpires()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var effects = server.System<SharedEntityEffectsSystem>();
        var status = server.System<StatusEffectsSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        EntityUid target = default;

        await server.WaitPost(() =>
        {
            target = em.SpawnEntity("MobHuman", map.GridCoords);
            SetStun(effects, target, TimeSpan.FromSeconds(10));
            SetStun(effects, target, TimeSpan.FromSeconds(0.5));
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

        await pair.CleanReturnAsync();
    }

    /// <summary>Проверяет немедленное снятие активного оглушения при установке нулевой длительности.</summary>
    [Test]
    public async Task SetZeroRemovesActiveStunImmediately()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var effects = server.System<SharedEntityEffectsSystem>();
        var status = server.System<StatusEffectsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid target = default;

        await server.WaitPost(() =>
        {
            target = em.SpawnEntity("MobHuman", map.GridCoords);
            SetStun(effects, target, TimeSpan.FromSeconds(10));
            SetStun(effects, target, TimeSpan.Zero);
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
