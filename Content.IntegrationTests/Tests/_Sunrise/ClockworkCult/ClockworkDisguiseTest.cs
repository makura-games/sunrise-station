using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.RadialConstruction;
using Content.Shared.Bible.Components;
using Content.Shared.Buckle;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Construction.Steps;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Lathe;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkDisguiseTest
{
    [TestCase("SunriseAltarCredence", 100, 2, 4)]
    [TestCase("SunriseRatvarWorkshop", 400, 3, 4)]
    [TestCase("SunriseCogscarabFabricator", 100, 2, 5)]
    public async Task StructureUnderDisguise(string prototype, int threshold, int minDrop, int maxDrop)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var disguise = server.System<DisguiseSystem>();
        var damage = server.System<DamageableSystem>();
        var examine = server.System<ExamineSystemShared>();
        EntityUid target = default;
        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, coords, 2);
            target = em.SpawnEntity(prototype, coords);
            var meta = em.GetComponent<MetaDataComponent>(target);
            var original = (meta.EntityName, meta.EntityDescription);
            var options = em.GetComponent<DisguisableComponent>(target).DisguisePrototypes;
            string[] expected = prototype == "SunriseAltarCredence"
                ? ["PottedPlant0", "Chair", "Stool", "GrilleBroken"]
                : ["Rack", "Table", "TableWood", "LockerSteel", "Girder", "Bookshelf"];
            Assert.That(options.Select(id => id.Id), Is.EquivalentTo(expected));

            var nearby = coords.Offset(new Vector2(0, 0.75f));
            var user = em.SpawnEntity("MobHuman", nearby);
            var outsider = em.SpawnEntity("MobHuman", nearby);
            em.EnsureComponent<ClockworkCultistComponent>(user);
            var slab = em.SpawnEntity("SunriseClockworkSlab", nearby);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, slab), Is.True);
            var tool = em.SpawnEntity("Crowbar", nearby);
            foreach (var option in options)
            {
                var image = server.ProtoMan.Index(option);
                Assert.That(disguise.TryDisguise(target, option), Is.True);
                Assert.That((meta.EntityName, meta.EntityDescription), Is.EqualTo((image.Name, image.Description)));
                Assert.That(examine.GetExamineText(target, outsider).ToString(), Does.Not.Contain(original.EntityName));
                Assert.That(examine.GetExamineText(target, user).ToString(), Does.Contain(original.EntityName));
                em.EventBus.RaiseLocalEvent(target, new InteractHandEvent(outsider, target));
                em.EventBus.RaiseLocalEvent(target, new ActivateInWorldEvent(outsider, target, true));
                em.EventBus.RaiseLocalEvent(target, new InteractUsingEvent(outsider, tool, target, coords));
                Assert.That(em.HasComponent<EntityStorageComponent>(target), Is.False);
                if (em.TryGetComponent<ClockworkWorkshopComponent>(target, out var workshop))
                    Assert.That(server.System<ClockworkWorkshopSystem>().CanOperate((target, workshop), user, true), Is.False);
                if (em.HasComponent<ClockworkAltarComponent>(target))
                    Assert.That(server.System<SharedBuckleSystem>().TryBuckle(outsider, outsider, target), Is.False);

                var anchor = new AnchorAttemptEvent(user, slab);
                var unanchor = new UnanchorAttemptEvent(user, slab);
                em.EventBus.RaiseLocalEvent(target, anchor);
                em.EventBus.RaiseLocalEvent(target, unanchor);
                Assert.That(anchor.Cancelled && unanchor.Cancelled, Is.True);
                damage.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Blunt"] = 2 } }, ignoreVariance: true);
                Assert.That(disguise.IsDisguised(target), Is.True);
                var reveal = new InteractUsingEvent(user, slab, target, coords);
                em.EventBus.RaiseLocalEvent(target, reveal);
                Assert.That(reveal.Handled, Is.True);
                Assert.That(disguise.IsDisguised(target), Is.False);
                Assert.That((meta.EntityName, meta.EntityDescription), Is.EqualTo(original));
            }

            em.EnsureComponent<BibleUserComponent>(outsider);
            var bible = em.SpawnEntity("Bible", nearby);
            Assert.That(disguise.TryDisguise(target, expected[0]), Is.True);
            var hit = new AfterInteractEvent(outsider, bible, target, coords, true);
            em.EventBus.RaiseLocalEvent(bible, hit);
            Assert.That(hit.Handled, Is.True);
            Assert.That(disguise.IsDisguised(target), Is.False);

            if (em.TryGetComponent<ClockworkAltarComponent>(target, out var altar))
            {
                altar.RitualSeconds = 3;
                altar.RitualVictim = outsider;
            }
            Assert.That(disguise.TryDisguise(target, expected[0]), Is.True);
            if (altar != null)
            {
                Assert.That(altar.RitualSeconds, Is.Zero);
                Assert.That(altar.RitualVictim, Is.Null);
            }
            Assert.That(em.HasComponent<GhostRoleComponent>(target), Is.False);
            // При двойном пороге срабатывает отдельное разрушение без добычи.
            damage.SetAllDamage(target, 0);
            damage.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Blunt"] = threshold } },
                ignoreResistances: true, ignoreVariance: true);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(target), Is.True);
            var count = 0;
            var stacks = em.EntityQueryEnumerator<StackComponent, TransformComponent>();
            while (stacks.MoveNext(out _, out var stack, out var xform))
            {
                if (xform.MapID == map.MapId && stack.StackTypeId == "Brass")
                    count += stack.Count;
            }
            Assert.That(count, Is.InRange(minDrop, maxDrop));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OverkillDestroysDisguisedAltarWithoutSalvage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid altar = default;
        await server.WaitAssertion(() =>
        {
            altar = em.SpawnEntity("SunriseAltarCredence", map.GridCoords);
            Assert.That(server.System<DisguiseSystem>().TryDisguise(altar, "Stool"), Is.True);
            server.System<DamageableSystem>().TryChangeDamage(altar,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 200 } }, ignoreResistances: true, ignoreVariance: true);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(altar), Is.True);
            var stacks = em.EntityQueryEnumerator<StackComponent, TransformComponent>();
            while (stacks.MoveNext(out _, out var stack, out var xform))
            {
                if (xform.MapID == map.MapId)
                    Assert.That(stack.StackTypeId.Id, Is.Not.EqualTo("Brass"));
            }
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("SunriseReplicaAltar", "Screwdriver", 4)]
    [TestCase("SunriseReplicaWorkshop", "Screwdriver", 4)]
    [TestCase("SunriseReplicaBeacon", "Screwdriver", 6)]
    [TestCase("SunriseReplicaChair", "Screwdriver", 1)]
    [TestCase("SunriseReplicaWall", "Welder", 1, "SunriseReplicaGear")]
    [TestCase("SunriseReplicaGear", "Screwdriver", 1)]
    [TestCase("SunriseReplicaTableFrame", "Wrench", 1)]
    [TestCase("SunriseReplicaTable", "Crowbar", 1, "SunriseReplicaTableFrame")]
    [TestCase("SunriseReplicaWindow", "Crowbar", 2)]
    [TestCase("SunriseReplicaDirectionalWindow", "Crowbar", 1)]
    [TestCase("SunriseReplicaWindoor", "Wirecutter", 2)]
    [TestCase("SunriseReplicaAshtray", "Screwdriver", 2)]
    public async Task DismantleReplica(string prototype, string toolId, int amount, string remainder = null)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        EntityUid target = default;
        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, coords, 2);
            target = em.SpawnEntity(prototype, coords);
            var user = em.SpawnEntity("MobHuman", coords.Offset(Vector2.UnitY));
            var tool = em.SpawnEntity(toolId, coords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, tool), Is.True);
            if (toolId == "Welder")
                Assert.That(server.System<ItemToggleSystem>().TryActivate(tool, user), Is.True);

            em.EventBus.RaiseLocalEvent(target, new InteractUsingEvent(user, tool, target, coords));
        });

        await pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(target), Is.True);
            var total = 0;
            var stacks = em.EntityQueryEnumerator<StackComponent, TransformComponent>();
            while (stacks.MoveNext(out _, out var stack, out var xform))
            {
                if (xform.MapID != map.MapId)
                    continue;

                Assert.That(stack.StackTypeId.Id, Is.Not.EqualTo("Brass"));
                if (stack.StackTypeId.Id == "SunriseTarnishedBrass")
                    total += stack.Count;
            }
            Assert.That(total, Is.EqualTo(amount));
            if (remainder != null)
            {
                var entities = em.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (entities.MoveNext(out _, out var meta, out var transform))
                {
                    if (transform.MapID == map.MapId && meta.EntityPrototype?.ID == remainder)
                        return;
                }
                Assert.Fail($"Missing {remainder}");
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReplicaRecipesUseSeparateMaterial()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 6);
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            var stack = em.SpawnEntity("SunriseTarnishedBrass", map.GridCoords);
            var sheets = em.GetComponent<StackComponent>(stack);
            Assert.That(sheets.Count, Is.EqualTo(30));
            Assert.That(server.ProtoMan.Index(sheets.StackTypeId).MaxCount, Is.EqualTo(30));
            var loot = em.SpawnEntity("SunriseTarnishedBrass10", map.GridCoords);
            Assert.That(em.GetComponent<StackComponent>(loot).Count, Is.EqualTo(10));
            var tiles = em.SpawnEntity("SunriseFloorTileItemBrass", map.GridCoords);
            ProtoId<ConstructionGraphPrototype> reclaimId = "SunriseReclaimTarnishedBrass";
            var reclaim = server.ProtoMan.Index(reclaimId);
            var input = (MaterialConstructionGraphStep) reclaim.Nodes["start"].Edges.Single().Steps.Single();
            Assert.That(input.EntityValid(tiles, em, em.ComponentFactory), Is.False);
            server.System<SharedStackSystem>().SetCount((tiles, em.GetComponent<StackComponent>(tiles)), 4);
            Assert.That(input.EntityValid(tiles, em, em.ComponentFactory), Is.True);
            Assert.That(input.Amount, Is.EqualTo(4));
            var real = em.SpawnEntity("SheetBrass", map.GridCoords);
            var builder = em.GetComponent<RadialBuilderMaterialComponent>(stack);
            var radial = server.System<RadialConstructionSystem>();
            Assert.That(radial.CanOpenMenu((stack, builder), user), Is.True);
            var recipes = server.ProtoMan.EnumeratePrototypes<RadialStructureRecipePrototype>()
                .Where(r => r.Category == builder.Category).ToArray();
            Assert.That(recipes, Has.Length.EqualTo(9));
            var x = -5;
            foreach (var recipe in recipes)
            {
                var construction = server.ProtoMan.Index(recipe.ResultConstruction);
                var graph = server.ProtoMan.Index(construction.Graph);
                var step = (MaterialConstructionGraphStep) graph.Nodes[construction.StartNode].Edges.Single().Steps.Single();
                Assert.That(step.EntityValid(stack, em, em.ComponentFactory), Is.True);
                Assert.That(step.EntityValid(real, em, em.ComponentFactory), Is.False);
                var copy = em.SpawnEntity(recipe.ResultPrototype!.Value, map.GridCoords.Offset(new Vector2(x++, 2)));
                Assert.That(em.HasComponent<ClockworkStructureComponent>(copy), Is.False);
                Assert.That(em.HasComponent<ClockworkAltarComponent>(copy), Is.False);
                Assert.That(em.HasComponent<LatheComponent>(copy), Is.False);
                Assert.That(em.HasComponent<DisguisableComponent>(copy), Is.False);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DestroyingReplicasDropsNoRealMaterials()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        string[] replicas =
        [
            "SunriseReplicaAltar",
            "SunriseReplicaWorkshop",
            "SunriseReplicaBeacon",
            "SunriseReplicaWall",
            "SunriseReplicaTableFrame",
            "SunriseReplicaChair",
            "SunriseReplicaTable",
            "SunriseReplicaWindow",
            "SunriseReplicaDirectionalWindow",
            "SunriseReplicaWindoor",
        ];
        var spawned = new EntityUid[replicas.Length];
        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 6);
            var damage = server.System<DamageableSystem>();
            for (var i = 0; i < replicas.Length; i++)
            {
                var ent = em.SpawnEntity(replicas[i], map.GridCoords.Offset(new Vector2(i - 5, 0)));
                spawned[i] = ent;
                damage.TryChangeDamage(ent, new DamageSpecifier { DamageDict = { ["Blunt"] = 1000 } },
                    ignoreResistances: true, ignoreVariance: true);
            }
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            foreach (var ent in spawned)
                Assert.That(em.Deleted(ent), Is.True);

            var stacks = em.EntityQueryEnumerator<StackComponent, TransformComponent>();
            while (stacks.MoveNext(out _, out var stack, out var xform))
            {
                if (xform.MapID == map.MapId)
                    Assert.Fail($"Unexpected material drop on replica destruction: {stack.StackTypeId}");
            }
        });
        await pair.CleanReturnAsync();
    }
}
