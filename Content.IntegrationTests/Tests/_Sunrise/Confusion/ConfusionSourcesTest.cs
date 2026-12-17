using System;
using Content.Shared._Sunrise.Confusion;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Flash;
using Content.Shared.Flash.Components;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Slippery;
using Content.Shared.StatusEffectNew;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Confusion;

[TestFixture]
public sealed class ConfusionSourcesTest
{
    private const int MetabolismWindowTicks = 150; // 5 секунд при 30 TPS.

    [Test]
    public async Task DrunkennessAndBloodlossKeepIndependentConfusionStrength()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var status = server.System<StatusEffectsSystem>();
        var confusion = server.System<ConfusionSystem>();
        var map = await pair.CreateTestMap();
        EntityUid target = default;

        await server.WaitPost(() =>
        {
            target = em.SpawnEntity("MobHuman", map.GridCoords);
            status.TrySetStatusEffectDuration(target, "StatusEffectDrunk", TimeSpan.FromSeconds(30));
        });
        await server.WaitAssertion(() => Assert.That(confusion.GetStrength(target), Is.Zero));

        await server.WaitPost(() =>
            status.TrySetStatusEffectDuration(target, "StatusEffectDrunk", TimeSpan.FromSeconds(120)));
        await server.WaitAssertion(() => Assert.That(confusion.GetStrength(target), Is.EqualTo(40).Within(0.01)));

        await server.WaitPost(() =>
        {
            status.TrySetStatusEffectDuration(target, "StatusEffectConfusion", TimeSpan.FromSeconds(60));
            status.TryRemoveStatusEffect(target, "StatusEffectDrunk");
        });
        await server.WaitAssertion(() => Assert.That(confusion.GetStrength(target), Is.EqualTo(60).Within(0.01)));

        await server.WaitPost(() =>
        {
            status.TrySetStatusEffectDuration(target, "StatusEffectBloodloss");
            status.TryRemoveStatusEffect(target, "StatusEffectConfusion");
        });
        // TryRemoveStatusEffect ставит сущность эффекта в очередь на удаление в конце тика.
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() => Assert.That(confusion.GetStrength(target), Is.EqualTo(12)));

        await server.WaitPost(() => status.TryRemoveStatusEffect(target, "StatusEffectBloodloss"));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(confusion.GetStrength(target), Is.Zero);
            Assert.That(em.HasComponent<ConfusedComponent>(target), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FlashConfusesOnlyItsUnprotectedTarget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var flash = server.System<SharedFlashSystem>();
        var status = server.System<StatusEffectsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid user = default, target = default;

        await server.WaitPost(() =>
        {
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            target = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<FlashImmunityComponent>(target);
            flash.Flash(target, user, null, TimeSpan.FromSeconds(3), 0.8f, displayPopup: false);
        });
        await server.WaitAssertion(() =>
            Assert.That(status.TryGetStatusEffect(target, "StatusEffectConfusion", out _), Is.False));

        await server.WaitPost(() =>
        {
            em.RemoveComponent<FlashImmunityComponent>(target);
            flash.Flash(target, user, null, TimeSpan.FromSeconds(3), 0.8f, displayPopup: false);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(status.TryGetStatusEffect(target, "StatusEffectConfusion", out _), Is.True);
            Assert.That(status.TryGetStatusEffect(user, "StatusEffectConfusion", out _), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SlipConfusionRespectsNoSlip()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var slip = server.System<SlipperySystem>();
        var status = server.System<StatusEffectsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid target = default, source = default;
        SlipperyComponent slippery = default!;

        await server.WaitPost(() =>
        {
            target = em.SpawnEntity("MobHuman", map.GridCoords);
            source = em.SpawnEntity(null, map.GridCoords);
            slippery = em.AddComponent<SlipperyComponent>(source);
            em.EnsureComponent<NoSlipComponent>(target);
            slip.TrySlip(source, slippery, target, requiresContact: false);
        });
        await server.WaitAssertion(() =>
            Assert.That(status.TryGetStatusEffect(target, "StatusEffectConfusion", out _), Is.False));

        await server.WaitPost(() =>
        {
            em.RemoveComponent<NoSlipComponent>(target);
            slip.TrySlip(source, slippery, target, requiresContact: false);
        });
        await server.WaitAssertion(() =>
            Assert.That(status.TryGetStatusEffect(target, "StatusEffectConfusion", out _), Is.True));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyPoweredBatonHitsConfuse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var status = server.System<StatusEffectsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid user = default, target = default, baton = default;

        await server.WaitPost(() =>
        {
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            target = em.SpawnEntity("MobHuman", map.GridCoords);
            baton = em.SpawnEntity("Stunbaton", map.GridCoords);
            em.EventBus.RaiseLocalEvent(baton, new MeleeHitEvent([target], user, baton, new(), null));
        });
        await server.WaitAssertion(() =>
            Assert.That(status.TryGetStatusEffect(target, "StatusEffectConfusion", out _), Is.False));

        await server.WaitPost(() =>
        {
            server.System<ItemToggleSystem>().TryActivate(baton, user);
            em.EventBus.RaiseLocalEvent(baton, new MeleeHitEvent([target], user, baton, new(), null));
        });
        await server.WaitAssertion(() =>
            Assert.That(status.TryGetStatusEffect(target, "StatusEffectConfusion", out _), Is.True));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TearGasConfusesOnContact()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid target = default;

        await server.WaitPost(() =>
        {
            target = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            server.System<ReactiveSystem>().DoEntityReaction(target, new Solution("TearGas", 1), ReactionMethod.Touch);
        });

        await server.WaitAssertion(() =>
            Assert.That(server.System<ConfusionSystem>().GetStrength(target), Is.EqualTo(12).Within(0.01)));

        await pair.CleanReturnAsync();
    }

    [TestCase("Desoxyephedrine", 5, false)]
    [TestCase("Desoxyephedrine", 20, true)]
    [TestCase("Nicotine", 5, false)]
    [TestCase("Nicotine", 35, true)]
    public async Task ReagentConfusionRespectsOverdose(string reagent, int dose, bool expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid target = default;

        await server.WaitPost(() =>
        {
            target = em.SpawnEntity("MobHuman", map.GridCoords);
            server.System<BloodstreamSystem>().TryAddToBloodstream(target, new Solution(reagent, dose));
        });
        await pair.RunTicksSync(MetabolismWindowTicks);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<StatusEffectsSystem>().TryGetStatusEffect(target, "StatusEffectConfusion", out _),
                Is.EqualTo(expected));
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("Stimulants", true)]
    [TestCase("Haloperidol", false)]
    public async Task MedicineTreatsConfusion(string reagent, bool clears)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid target = default;

        await server.WaitPost(() =>
        {
            target = em.SpawnEntity("MobHuman", map.GridCoords);
            server.System<StatusEffectsSystem>().TrySetStatusEffectDuration(target, "StatusEffectConfusion", TimeSpan.FromSeconds(60));
            server.System<BloodstreamSystem>().TryAddToBloodstream(target, new Solution(reagent, 5));
        });
        await pair.RunTicksSync(MetabolismWindowTicks);

        await server.WaitAssertion(() =>
        {
            var strength = server.System<ConfusionSystem>().GetStrength(target);
            if (clears)
                Assert.That(strength, Is.Zero);
            else
                Assert.That(strength, Is.InRange(1d, 49d));
        });

        await pair.CleanReturnAsync();
    }
}
