using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared.Maps;
using Robust.Shared.Maths;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkWave3HeartTest
{
    private static readonly EntProtoId RulePrototype = "ClockworkCult";

    [Test]
    public async Task PassivePowerIsCombinedAndDiscardedAfterRuleEnds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            var ticker = server.System<GameTicker>();
            var uid = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(uid);
            var rule = server.EntMan.GetComponent<ClockworkCultRuleComponent>(uid);
            var pulses = server.System<ClockworkPowerPulseSystem>();
            var before = rule.ClockworkPower;
            pulses.QueuePower(3);
            pulses.QueuePower(7);
            Assert.That(rule.ClockworkPower, Is.EqualTo(before));
            pulses.Update(0f);
            Assert.That(rule.ClockworkPower, Is.EqualTo(before + 10));
            pulses.Update(0f);
            Assert.That(rule.ClockworkPower, Is.EqualTo(before + 10));

            pulses.QueuePower(5);
            ticker.EndGameRule(uid);
            pulses.Update(0f);
            Assert.That(rule.ClockworkPower, Is.EqualTo(before + 10));
            server.EntMan.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShaderSnapshotUsesActualOpeningTimeAndBreachState()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var em = server.EntMan;
            var ticker = server.System<GameTicker>();
            var uid = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(uid);
            var rule = em.GetComponent<ClockworkCultRuleComponent>(uid);
            var arkUid = em.SpawnEntity("SunriseArkOfClockworkJusticar", map.GridCoords);
            var ark = em.GetComponent<ArkOfClockworkJusticarComponent>(arkUid);
            rule.Stage = ClockworkCultStage.SummoningArk;
            rule.ActiveArk = arkUid;
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            ark.ActivationStage = ClockworkArkStage.Opening;
            ark.OpeningStartTime = now - TimeSpan.FromSeconds(2);
            ark.CountdownEnd = now + TimeSpan.FromSeconds(7);
            var heart = server.System<HeartOfRatvarSystem>();
            var snapshot = heart.BuildCurrentShaderPhaseEvent();
            Assert.That(snapshot.Phase, Is.EqualTo(ClockworkWorldShaderPhase.Impending));
            Assert.That(snapshot.Duration, Is.EqualTo(9f));
            Assert.That(snapshot.Elapsed, Is.EqualTo(2f));
            Assert.That(snapshot.Breaching, Is.False);

            ark.Breaching = true;
            ark.BreachStartTime = now - TimeSpan.FromSeconds(1);
            snapshot = heart.BuildCurrentShaderPhaseEvent();
            Assert.That(snapshot.Breaching, Is.True);
            Assert.That(snapshot.Elapsed, Is.EqualTo(1f));
            Assert.That(snapshot.Duration, Is.EqualTo((float) ark.BreachDuration.TotalSeconds));
            ark.Disrupting = true;
            Assert.That(heart.BuildCurrentShaderPhaseEvent().Phase, Is.EqualTo(ClockworkWorldShaderPhase.None));
            ticker.EndGameRule(uid);
            em.DeleteEntity(arkUid);
            em.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StructureCastBonusUsesConfiguredRadiusAndStrongestModifier()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var em = server.EntMan;
            var maps = server.System<SharedMapSystem>();
            var tiles = server.ResolveDependency<ITileDefinitionManager>();
            var plating = (ContentTileDefinition) tiles["Plating"];
            for (var x = 0; x <= 4; x++)
                maps.SetTile(map.Grid, new Vector2i(x, 0), new Tile(plating.TileId));
            var user = em.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 3.5f, 0.5f));
            var structureUid = em.SpawnEntity("SunriseHeraldsBeacon", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var structure = em.GetComponent<ClockworkStructureComponent>(structureUid);
            Assert.That(em.GetComponent<TransformComponent>(structureUid).Anchored, Is.True);
            var enchant = server.System<ClockworkItemEnchantSystem>();
            var delay = TimeSpan.FromSeconds(8);
            structure.BonusRadius = 2f;
            structure.CastTimeModifier = 0.25f;
            Assert.That(enchant.GetCastDelay(delay, user), Is.EqualTo(delay));
            structure.BonusRadius = 4f;
            Assert.That(enchant.GetCastDelay(delay, user), Is.EqualTo(TimeSpan.FromSeconds(2)));

            var secondUid = em.SpawnEntity("SunriseHeraldsBeacon", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
            var second = em.GetComponent<ClockworkStructureComponent>(secondUid);
            Assert.That(em.GetComponent<TransformComponent>(secondUid).Anchored, Is.True);
            second.BonusRadius = 4f;
            second.CastTimeModifier = 0.75f;
            Assert.That(enchant.GetCastDelay(delay, user), Is.EqualTo(TimeSpan.FromSeconds(2)));
            structure.BonusRadius = float.NaN;
            Assert.That(enchant.GetCastDelay(delay, user), Is.EqualTo(TimeSpan.FromSeconds(6)));
            em.DeleteEntity(structureUid);
            em.DeleteEntity(secondUid);
            em.DeleteEntity(user);
        });
        await pair.CleanReturnAsync();
    }
}
