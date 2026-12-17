using System;
using Content.Server._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.ActionBlocker;
using Content.Shared.Bible.Components;
using Content.Shared.Cuffs;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkSlabStunTest
{
    private static readonly EntProtoId Slab = "SunriseClockworkSlab";
    private static readonly ProtoId<ItemEnchantPrototype> Stun = "ClockworkEnchantSlabStun";
    private const string Drain = "SunriseStatusEffectStaminaDrain";

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: SunriseTestSlabHighStaminaTarget
          parent: MobHuman
          components:
          - type: Stamina
            baseCritThreshold: 1000
        """;

    [Test]
    public async Task SlabKnocksDownWithoutParalysisAndDrainsUntilStaminaCrit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var hands = server.System<SharedHandsSystem>();
        var cuffs = server.System<SharedCuffableSystem>();
        var status = server.System<StatusEffectsSystem>();
        EntityUid user = default, target = default, handcuffs = default, slab = default;
        bool prepared = false, startedCuffing = false;

        await server.WaitPost(() =>
        {
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            target = em.SpawnEntity("MobHuman", map.GridCoords);
            server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false);
            slab = em.SpawnEntity(Slab, map.GridCoords);
            prepared = hands.TryPickupAnyHand(user, slab) &&
                server.System<ClockworkItemEnchantSystem>().TryApplyEnchant(slab, Stun, user);
            em.EventBus.RaiseLocalEvent(slab, new AfterInteractEvent(user, slab, target, map.GridCoords, true));
            hands.TryDrop(user, slab);
            handcuffs = em.SpawnEntity("Handcuffs", map.GridCoords);
            prepared &= hands.TryPickupAnyHand(user, handcuffs);
        });
        await pair.RunSeconds(1.1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(prepared, Is.True);
            Assert.That(em.HasComponent<KnockedDownComponent>(target), Is.True);
            Assert.That(em.HasComponent<StunnedComponent>(target), Is.False);
        });
        await server.WaitPost(() => startedCuffing = cuffs.TryCuffing(user, target, handcuffs));
        await pair.RunSeconds(3.6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(startedCuffing, Is.True);
            Assert.That(cuffs.IsCuffed((target, null)), Is.True);
            Assert.That(em.HasComponent<KnockedDownComponent>(target), Is.False);
        });

        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<StaminaComponent>(target).Critical, Is.True);
            Assert.That(status.HasStatusEffect(target, Drain), Is.False, "Истощение заканчивается при стамина-крите.");
        });
        await pair.RunSeconds(11f);
        await server.WaitAssertion(() => Assert.That(em.GetComponent<StaminaComponent>(target).Critical, Is.False));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DrainExpiresWithoutReachingCrit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid target = default;
        var applied = false;
        float damageAtExpiry = 0f;
        await server.WaitPost(() =>
        {
            target = em.SpawnEntity("SunriseTestSlabHighStaminaTarget", map.GridCoords);
            applied = server.System<StatusEffectsSystem>()
                .TrySetStatusEffectDuration(target, Drain, TimeSpan.FromSeconds(13));
        });
        await pair.RunSeconds(13.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(applied, Is.True);
            Assert.That(server.System<StatusEffectsSystem>().HasStatusEffect(target, Drain), Is.False);
            var stamina = em.GetComponent<StaminaComponent>(target);
            Assert.That(stamina.Critical, Is.False);
            Assert.That(stamina.StaminaDamage, Is.GreaterThan(0f));
            damageAtExpiry = stamina.StaminaDamage;
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
            Assert.That(em.GetComponent<StaminaComponent>(target).StaminaDamage, Is.LessThan(damageAtExpiry)));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DrainWaitsForFrozenTargetsPersonalTime()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var dilation = server.System<SharedTimeDilationSystem>();
        EntityUid target = default, source = default;
        await server.WaitPost(() =>
        {
            target = em.SpawnEntity("MobHuman", map.GridCoords);
            source = em.SpawnEntity(null, map.GridCoords);
            dilation.Apply(target, source, null, new TimeDilationModifiers(1f, 1f, 1f, 0f));
            server.System<StatusEffectsSystem>().TrySetStatusEffectDuration(target, Drain, TimeSpan.FromSeconds(13));
        });
        await pair.RunSeconds(2.1f);
        await server.WaitAssertion(() => Assert.That(em.GetComponent<StaminaComponent>(target).StaminaDamage, Is.Zero));
        await server.WaitPost(() => dilation.RemoveSource(target, source));
        await pair.RunSeconds(1.1f);
        await server.WaitAssertion(() => Assert.That(em.GetComponent<StaminaComponent>(target).StaminaDamage, Is.EqualTo(10f)));
        await pair.CleanReturnAsync();
    }

    [TestCase("chaplain")]
    [TestCase("cultist")]
    public async Task ProtectedTargetsAreNotParalyzedOrDrained(string protection)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid target = default;
        await server.WaitPost(() =>
        {
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            target = em.SpawnEntity("MobHuman", map.GridCoords);
            var cultists = server.System<ClockworkCultistSystem>();
            cultists.TryConvertCultist(user, giveConversionItem: false);
            if (protection == "chaplain")
                em.AddComponent<BibleUserComponent>(target);
            else
                cultists.TryConvertCultist(target, giveConversionItem: false);
            var slab = em.SpawnEntity(Slab, map.GridCoords);
            server.System<SharedHandsSystem>().TryPickupAnyHand(user, slab);
            server.System<ClockworkItemEnchantSystem>().TryApplyEnchant(slab, Stun, user);
            em.EventBus.RaiseLocalEvent(slab, new AfterInteractEvent(user, slab, target, map.GridCoords, true));
        });
        await pair.RunSeconds(6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<ActionBlockerSystem>().CanMove(target), Is.True);
            Assert.That(em.GetComponent<StaminaComponent>(target).StaminaDamage, Is.Zero);
            Assert.That(server.System<StatusEffectsSystem>().HasStatusEffect(target, Drain), Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
