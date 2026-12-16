using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.Xenobiology;
using Content.Shared.Movement.Pulling.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._Sunrise.Xenobiology;
using Content.Shared._Sunrise.Xenobiology.EntityEffects;
using Content.Shared.Chemistry.Components;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Robust.Shared.Containers;
using Content.Server.Polymorph.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.EntityEffects;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.Xenobiology;

public sealed class SlimeLifecycleTest : GameTest
{
    [Test]
    public async Task FeedingAttachesAndReleasesHuman()
    {
        var em = Server.EntMan;
        await Server.WaitAssertion(() =>
        {
            var map = Server.System<SharedMapSystem>().CreateMap(out _);
            var slime = em.SpawnEntity("SunriseSlimeGray", new EntityCoordinates(map, 0, 0));
            var human = em.SpawnEntity("MobHuman", new EntityCoordinates(map, 0.5f, 0));
            var brain = Server.System<SlimeBrainSystem>();
            var pull = em.GetComponent<PullableComponent>(human);
            var comp = em.GetComponent<SlimeComponent>(slime);
            Assert.That(brain.TryFeed((slime, comp), human), Is.True);
            Assert.That(pull.Puller, Is.EqualTo(slime));
            Assert.That(brain.TryFeed((slime, comp), human), Is.True);
            Assert.That(Server.System<SharedSolutionContainerSystem>().TryGetSolution(human, "bloodstream", out _, out var blood));
            Assert.That(blood!.GetTotalPrototypeQuantity("Haloperidol").Float(), Is.EqualTo(2f));
            brain.Release(slime, human);
            Assert.That(pull.Puller, Is.Null);
            em.DeleteEntity(map);
        });
    }

    [Test]
    public async Task CaptureUsesFiveSharedSlots()
    {
        var em = Server.EntMan;
        await Server.WaitAssertion(() =>
        {
            var map = Server.System<SharedMapSystem>().CreateMap(out _);
            var position = new EntityCoordinates(map, 0, 0);
            var user = em.SpawnEntity("MobHuman", position);
            var cannon = em.SpawnEntity("WeaponXenobiologyCannon", position);
            var storage = Server.System<SharedContainerSystem>().GetContainer(cannon, "storagebase");
            foreach (var id in new[] { "MobMonkey", "SunriseSlimeGray", "MobSlimesPet", "MobAdultSlimesBlue", "MobKobold", "MobCow" })
            {
                var target = em.SpawnEntity(id, position);
                var ev = new AfterInteractEvent(user, cannon, target, position, true);
                em.EventBus.RaiseLocalEvent(cannon, ev);
                Assert.That(storage.Contains(target), Is.EqualTo(id != "MobCow"), id);
            }

            Assert.That(storage.ContainedEntities.Count, Is.EqualTo(5));
            em.DeleteEntity(map);
        });
    }

    [Test]
    public async Task PyriteCloaksNearbyMob()
    {
        var em = Server.EntMan;
        EntityUid map = default;
        EntityUid human = default;
        await Server.WaitAssertion(() =>
        {
            map = Server.System<SharedMapSystem>().CreateMap(out _);
            human = em.SpawnEntity("MobHuman", new EntityCoordinates(map, 0, 0));
            var extract = em.SpawnEntity("SunriseSlimeExtractPyrite", new EntityCoordinates(map, 1, 0));
            var solutions = Server.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(extract, "slimeExtractInput", out var input, out _));
            Assert.That(solutions.TryAddReagent(input!.Value, "Blood", 15));
        });

        await Pair.RunTicksSync(200);
        await Server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<StealthComponent>(human), Is.True);
            Assert.That(Server.System<SharedStealthSystem>().GetVisibility(human), Is.EqualTo(-1));
            em.DeleteEntity(map);
        });
    }

    [Test]
    public async Task FiveUnitsChangeSpecies()
    {
        var em = Server.EntMan;
        var solutions = Server.System<SharedSolutionContainerSystem>();
        EntityUid map = default;
        await Server.WaitAssertion(() =>
        {
            map = Server.System<SharedMapSystem>().CreateMap(out _);
            var position = new EntityCoordinates(map, 0, 0);
            foreach (var reagent in new[] { "SunriseSlimeVulpkaninMutator", "SunriseSlimePersonMutator", "SunriseSlimeFelinidMutator" })
            {
                var human = em.SpawnEntity("MobHuman", position);
                Assert.That(solutions.TryGetSolution(human, "bloodstream", out var blood, out _));
                Assert.That(solutions.TryAddReagent(blood!.Value, reagent, 5));
            }
        });

        await Pair.RunTicksSync(450);
        await Server.WaitAssertion(() =>
        {
            var species = em.EntityQuery<PolymorphedEntityComponent, HumanoidProfileComponent>()
                .Select(pair => pair.Item2.Species).Select(id => id.ToString()).ToArray();
            Assert.That(species, Is.EquivalentTo(new[] { "Vulpkanin", "SlimePerson", "Felinid" }));
            em.DeleteEntity(map);
        });
    }

    [Test]
    public async Task ProcessorCollectsSteroidCorpseAndExtractReactsOnce()
    {
        var em = Server.EntMan;
        var solutions = Server.System<SharedSolutionContainerSystem>();
        EntityUid map = default;
        EntityUid corpse = default;
        EntityUid green = default;
        await Server.WaitAssertion(() =>
        {
            map = Server.System<SharedMapSystem>().CreateMap(out _);
            var position = new EntityCoordinates(map, 0, 0);
            var processor = em.SpawnEntity("SunriseSlimeProcessor", position);
            Server.System<PowerReceiverSystem>().SetNeedsPower(processor, false);
            corpse = em.SpawnEntity("SunriseSlimeGray", position);
            Server.System<SharedEntityEffectsSystem>().TryApplyEffect(corpse, new SlimeSteroid());
            Assert.That(em.GetComponent<SlimeComponent>(corpse).SlimeSteroidAmount, Is.EqualTo(1));
            Server.System<MobStateSystem>().ChangeMobState(corpse, MobState.Dead);
            green = em.SpawnEntity("SunriseSlimeExtractGreen", position);
            Assert.That(solutions.TryGetSolution(green, "slimeExtractInput", out var input, out _), Is.True);
            Assert.That(solutions.TryAddReagent(input!.Value, "Blood", 15), Is.True);
            Assert.That(em.GetComponent<SlimeExtractComponent>(green).RemainingUses, Is.EqualTo(1));
        });

        await Pair.RunTicksSync(600);
        await Server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(corpse), Is.True);
            Assert.That(em.EntityQuery<SlimeExtractComponent, MetaDataComponent>().Count(e =>
                e.Item2.EntityPrototype?.ID == "SunriseSlimeExtractGray"), Is.EqualTo(2));
            Assert.That(em.GetComponent<SlimeExtractComponent>(green).RemainingUses, Is.Zero);
            Assert.That(em.HasComponent<RefillableSolutionComponent>(green), Is.False);
            Assert.That(solutions.TryGetDrainableSolution(green, out var drain, out var output), Is.True);
            Assert.That(output!.GetTotalPrototypeQuantity("SunriseSlimeVulpkaninMutator").Float(), Is.EqualTo(5f));
            solutions.SplitSolution(drain!.Value, 5);
            Assert.That(output.MaxVolume.Float(), Is.Zero);
            em.DeleteEntity(map);
        });
    }
}
