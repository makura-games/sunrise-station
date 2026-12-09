using System.Linq;
using Robust.Shared.Prototypes;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
[NonParallelizable]
public sealed class ClockworkPartRespawnTest
{
    private static readonly EntProtoId RulePrototype = "ClockworkCult";
    [TestCase("direct")]
    [TestCase("queued")]
    [TestCase("container")]
    [TestCase("supermatter")]
    public async Task MissingPartsReturnOnlyWhileTheirSealsRemain(string deletion)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var system = server.System<HeartOfRatvarSystem>();
        EntityUid heart = default, ruleEntity = default;
        await server.WaitAssertion(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleEntity = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleEntity);
            var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEntity);
            heart = em.SpawnEntity("SunriseHeartOfRatvar", map.GridCoords);
            rule.ActiveHeart = heart;
            rule.Stage = ClockworkCultStage.BreakSeals;
            var parts = new[]
            {
                em.SpawnEntity("SunriseClockworkSealDial", map.GridCoords),
                em.SpawnEntity("SunriseClockworkSealUpper", map.GridCoords),
                em.SpawnEntity("SunriseClockworkSealLower", map.GridCoords),
            };
            var bag = em.SpawnEntity("ClothingBackpack", map.GridCoords);
            var innerBag = em.SpawnEntity("ClothingBackpack", map.GridCoords);
            var containers = server.System<SharedContainerSystem>();
            var outer = containers.EnsureContainer<Container>(bag, "test");
            var inner = containers.EnsureContainer<Container>(innerBag, "test");
            containers.Insert(innerBag, outer, force: true);
            var crystal = em.SpawnEntity("SupermatterCrystal", map.GridCoords);
            foreach (var part in parts)
            {
                if (deletion == "queued")
                    em.QueueDeleteEntity(part);
                else if (deletion == "container")
                    Assert.That(containers.Insert(part, inner, force: true), Is.True);
                else if (deletion == "supermatter")
                {
                    var collision = new EndCollideEvent(crystal, part, "fix1", "fix1",
                        em.GetComponent<FixturesComponent>(crystal).Fixtures.First().Value,
                        em.GetComponent<FixturesComponent>(part).Fixtures.First().Value,
                        em.GetComponent<PhysicsComponent>(crystal), em.GetComponent<PhysicsComponent>(part));
                    em.EventBus.RaiseLocalEvent(crystal, ref collision);
                    Assert.That(em.IsQueuedForDeletion(part), Is.True);
                }
                else
                    em.DeleteEntity(part);
            }
            if (deletion == "container")
                em.DeleteEntity(bag);
            em.DeleteEntity(crystal);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            system.CheckPartsStationBounds();
            var parts = em.EntityQuery<ClockworkPartComponent>().ToArray();
            Assert.That(parts.Select(p => p.PartType), Is.EquivalentTo(ClockworkParts.Types));
            foreach (var part in parts)
                Assert.That(em.GetComponent<TransformComponent>(part.Owner).GridUid, Is.EqualTo(map.Grid.Owner));
            system.CheckPartsStationBounds();
            Assert.That(em.EntityQuery<ClockworkPartComponent>().Count(), Is.EqualTo(3));

            // Установленные детали не должны восстанавливаться.
            var heartComponent = em.GetComponent<HeartOfRatvarComponent>(heart);
            heartComponent.CurseDial = false;
            heartComponent.CurseUpper = false;
            heartComponent.CurseLower = false;
            foreach (var part in parts)
                em.DeleteEntity(part.Owner);
            system.CheckPartsStationBounds();
            Assert.That(em.EntityQuery<ClockworkPartComponent>(), Is.Empty);

            // Потеря Сердца откатывает ритуал и запрещает восстановление даже оставшихся печатей.
            heartComponent.CurseDial = true;
            em.DeleteEntity(heart);
            system.CheckPartsStationBounds();
            Assert.That(em.EntityQuery<ClockworkPartComponent>(), Is.Empty);
            em.DeleteEntity(ruleEntity);
        });
        await pair.CleanReturnAsync();
    }
}
