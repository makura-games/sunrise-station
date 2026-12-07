using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Robust.Shared.Prototypes;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Buckle;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkAltarMindTest
{
    private static readonly EntProtoId RulePrototype = "ClockworkCult";

    [TestCase("never", false)]
    [TestCase("never", true)]
    [TestCase("owned", false)]
    [TestCase("visiting", false)]
    [TestCase("visiting", true)]
    [TestCase("departed", false)]
    public async Task AltarRequiresMindHistoryButAllowsGhosts(string state, bool extract)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var minds = server.System<SharedMindSystem>();
        var cultists = server.System<ClockworkCultistSystem>();
        var map = await pair.CreateTestMap();
        EntityUid victim = default, altar = default, ruleEntity = default;
        ClockworkCultRuleComponent rule = default;
        var initialPower = 0;

        await server.WaitAssertion(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleEntity = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleEntity);
            rule = entities.GetComponent<ClockworkCultRuleComponent>(ruleEntity);
            var cultist = entities.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0f)));
            Assert.That(cultists.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);
            altar = entities.SpawnEntity("SunriseAltarCredence", map.GridCoords);
            victim = entities.SpawnEntity("MobHuman", map.GridCoords);
            if (state != "never")
            {
                var (mind, component) = minds.CreateMind(null, "Altar test");
                minds.TransferTo(mind, victim);
                if (state == "visiting")
                {
                    var ghost = entities.SpawnEntity("MobObserver", map.GridCoords);
                    minds.Visit(mind, ghost, component);
                    Assert.That(component.VisitingEntity, Is.EqualTo(ghost));
                    Assert.That(minds.TryGetMind(victim, out _, out _), Is.True);
                }
                else if (state == "departed")
                {
                    var ghost = entities.SpawnEntity("MobObserver", map.GridCoords);
                    minds.TransferTo(mind, ghost);
                    Assert.That(minds.TryGetMind(victim, out _, out _), Is.False);
                    Assert.That(entities.GetComponent<MindContainerComponent>(victim).LastMindStored, Is.EqualTo(mind));
                }
            }

            if (extract)
                entities.EnsureComponent<Content.Shared.Mindshield.Components.MindShieldComponent>(victim);

            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(victim, cultist, altar), Is.True);
            var ritual = entities.GetComponent<ClockworkAltarComponent>(altar);
            ritual.RitualVictim = victim;
            ritual.RitualSeconds = (extract ? ritual.SoulExtractThresholdSeconds : ritual.ConvertThresholdSeconds) - 1;
            ritual.NextSecond = TimeSpan.Zero;
            initialPower = rule.ClockworkPower;
        });
        await pair.RunSeconds(2.2f);
        await server.WaitAssertion(() =>
        {
            if (state == "never")
            {
                Assert.That(entities.Deleted(victim), Is.False);
                Assert.That(cultists.IsCultist(victim), Is.False);
                Assert.That(entities.GetComponent<ClockworkAltarComponent>(altar).RitualSeconds, Is.Zero);
                Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower));
            }
            else if (extract)
            {
                Assert.That(entities.Deleted(victim), Is.True);
                Assert.That(rule.ClockworkPower, Is.GreaterThan(initialPower));
            }
            else
            {
                Assert.That(cultists.IsCultist(victim), Is.True);
                Assert.That(rule.ClockworkPower, Is.GreaterThan(initialPower));
            }

            entities.DeleteEntity(ruleEntity);
            entities.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }
}
