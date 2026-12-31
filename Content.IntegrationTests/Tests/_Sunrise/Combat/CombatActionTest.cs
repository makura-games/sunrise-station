using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.CombatMode;
using Content.Shared.Pulling.Events;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Combat;

public sealed class CombatActionTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task ShoveOnSelfKeepsWeaponInHand()
    {
        var weapon = ToServer(await PlaceInHands("Crowbar"));
        var shoved = false;
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(SPlayer, true);
            var melee = SEntMan.GetComponent<MeleeWeaponComponent>(weapon);
            melee.NextAttack = TimeSpan.Zero;
            shoved = SEntMan.System<SharedMeleeWeaponSystem>().AttemptDisarmAttack(SPlayer, weapon, melee, SPlayer);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(shoved, Is.False);
            Assert.That(HandSys.IsHolding(SPlayer, weapon), Is.True);
        });
    }

    [Test]
    public async Task CombatImpactFlagReplicatesForPullPrediction()
    {
        var thrown = await SpawnEntity("ShardGlass", ToServer(TargetCoords));
        var netThrown = default(NetEntity);
        var throwSucceeded = false;
        var serverCancelled = false;
        var clientCancelled = false;
        var clientImpact = false;
        await Server.WaitPost(() =>
        {
            throwSucceeded = SEntMan.System<ThrowingSystem>().TryThrow(thrown, Vector2.UnitX, 8f, SPlayer,
                pushbackRatio: 0f);
            if (!throwSucceeded)
                return;

            var component = SEntMan.GetComponent<ThrownItemComponent>(thrown);
            component.SunriseCombatImpact = true;
            SEntMan.Dirty(thrown, component);
            netThrown = SEntMan.GetNetEntity(thrown);
            var attempt = new BeingPulledAttemptEvent(SPlayer, thrown);
            SEntMan.EventBus.RaiseLocalEvent(thrown, attempt, true);
            serverCancelled = attempt.Cancelled;
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(throwSucceeded, Is.True);
            Assert.That(serverCancelled, Is.True);
        });
        await Client.WaitPost(() =>
        {
            var clientThrown = CEntMan.GetEntity(netThrown);
            clientImpact = CEntMan.GetComponent<ThrownItemComponent>(clientThrown).SunriseCombatImpact;
            var attempt = new BeingPulledAttemptEvent(CEntMan.GetEntity(Player), clientThrown);
            CEntMan.EventBus.RaiseLocalEvent(clientThrown, attempt, true);
            clientCancelled = attempt.Cancelled;
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(clientImpact, Is.True);
            Assert.That(clientCancelled, Is.True);
        });
    }
}
