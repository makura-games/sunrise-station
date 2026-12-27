using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Helpers;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Sunrise.Combat;
using Content.Shared.Weapons.Melee.Events;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Combat;

public sealed class CombatActionTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task PredictedSwingRegistersOnceForTwoTargets()
    {
        var first = await SpawnTarget("MobHuman");
        var second = await SpawnEntity("MobHuman", ToServer(PlayerCoords).Offset(new Vector2(0, 0.8f)));
        var secondNet = SEntMan.GetNetEntity(second);
        await SetCombatMode(true);
        await Server.WaitPost(() => SEntMan.EnsureComponent<TestListenerComponent>(SPlayer));
        await RunTicks(5);

        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(
            new HeavyAttackEvent(Player, new List<NetEntity> { first, secondNet }, TargetCoords)));
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            var result = GetEvents<SunriseCombatResolvedEvent>(SPlayer).Single();
            Assert.That(result.Wide, Is.True);
            Assert.That(result.Action, Is.EqualTo(SunriseCombatAction.UnarmedHit));
            var hits = GetEvents<SunriseBeforeMeleeDamageEvent>(SPlayer).ToArray();
            Assert.That(hits.Select(h => h.Target), Is.EquivalentTo(new[] { ToServer(first), second }));
            Assert.That(hits.All(h => h.ActionId == result.ActionId), Is.True);
        });
    }
}
