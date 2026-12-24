#nullable enable
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.HealingCores;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.HealingCores;

/// <summary>
/// Ядро легиона: лечит один раз и только пока не испортилось, а закреплённое не портится.
/// </summary>
[TestOf(typeof(HealingCoreSystem))]
public sealed class HealingCoreTest : SurfaceFixture
{
    private const string Core = "SunriseLegionCore";
    private const string PerishingCore = "SunriseHealingCoreTestCore";
    private const string Stabilizer = "SunriseCoreStabilizer";
    private const float Wound = 60f;

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: {Core}
  id: {PerishingCore}
  components:
  - type: Perishable
    rotAfter: 1
    perishUpdateRate: 1
";

    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interaction = default!;

    [Test]
    public async Task FreshCoreHealsOnce()
    {
        var user = await SpawnWounded();
        var core = await SpawnAtPosition(Core, At(0, 0));

        var wound = await UseOnSelf(user, core);
        Assert.That(wound, Is.LessThan(Wound));
        Assert.That(SEntMan.Deleted(core), Is.True, "The core must be spent");
    }

    [Test]
    public async Task OnlyStableCoreOutlivesDecay()
    {
        var user = await SpawnWounded();
        var spoiled = await SpawnAtPosition(PerishingCore, At(0, 0));
        var stable = await SpawnAtPosition(PerishingCore, At(0, 0));

        await Server.WaitAssertion(() =>
        {
            Assert.That(SpendsStabilizer(user, stable), Is.True);
            Assert.That(SpendsStabilizer(user, stable), Is.False, "The core is already stable");
        });

        await RunServer(1.5f);
        await Server.WaitAssertion(() => Assert.That(SpendsStabilizer(user, spoiled), Is.False, "It is too late"));

        var wound = await UseOnSelf(user, spoiled);
        Assert.That(wound, Is.EqualTo(Wound));
        Assert.That(SEntMan.Deleted(spoiled), Is.False);

        wound = await UseOnSelf(user, stable);
        Assert.That(wound, Is.LessThan(Wound));
        Assert.That(SEntMan.Deleted(stable), Is.True, "The core must be spent");
    }

    private async Task<EntityUid> SpawnWounded()
    {
        var user = await SpawnAtPosition(Player, At(0, 0));
        await Server.WaitPost(() => Damage(user, Wound));
        return user;
    }

    /// <summary>
    /// Прикладывает ядро к своим ранам, ждёт конца лечения и возвращает оставшийся урон.
    /// </summary>
    private async Task<float> UseOnSelf(EntityUid user, EntityUid core)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(_hands.TryPickupAnyHand(user, core), Is.True);
            _interaction.UseInHandInteraction(user, core);
        });

        await RunServer(1.2f);
        return _damageable.GetTotalDamage(user).Float();
    }

    /// <summary>
    /// Пробует закрепить ядро и отвечает, потрачено ли на это средство.
    /// </summary>
    private bool SpendsStabilizer(EntityUid user, EntityUid core)
    {
        var stabilizer = SSpawnAtPosition(Stabilizer, At(0, 0));
        _interaction.InteractUsing(user, stabilizer, core, At(0, 0));
        return SEntMan.IsQueuedForDeletion(stabilizer);
    }
}
