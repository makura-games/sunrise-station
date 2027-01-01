using System;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Starlight.Structures.Flip;
using Content.Shared._Starlight.Weapons.Cover.Components;
using Content.Shared._Starlight.Weapons.Cover.Systems;
using Content.Shared._Sunrise.Movement.Pulling;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Client.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Structures;

public sealed class CoverAndFlipTests : InteractionTest
{
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<DamageTypePrototype> Mangleness = "Mangleness";

    [Test]
    public async Task SteelBarricadeTakesSixSandbags()
    {
        await SpawnTarget("BarricadeSteel");
        for (var i = 1; i <= 6; i++)
        {
            await InteractUsing("MaterialSandbag1");
            AssertPrototype(i == 6 ? "BarricadeSteelSand" : "BarricadeSteelSandFrame");
            var expectedNode = i == 6 ? "steelSand" : $"steelSand{i}";
            await Server.WaitAssertion(() =>
            {
                var target = ToServer(Target!.Value);
                var construction = SEntMan.GetComponent<Content.Server.Construction.Components.ConstructionComponent>(target);
                Assert.That(construction.Node, Is.EqualTo(expectedNode));
            });
        }
    }

    [TestCase("BarricadeWood", Content.Shared._Sunrise.Weapons.Enums.PierceLevel.Wood)]
    [TestCase("BarricadeSteel", Content.Shared._Sunrise.Weapons.Enums.PierceLevel.Metal)]
    [TestCase("BarricadeSandbags", Content.Shared._Sunrise.Weapons.Enums.PierceLevel.Metal)]
    [TestCase("BarricadeSandbagsFrame", Content.Shared._Sunrise.Weapons.Enums.PierceLevel.Metal)]
    [TestCase("BarricadeSteelSand", Content.Shared._Sunrise.Weapons.Enums.PierceLevel.HardenedMetal)]
    public async Task BarricadesHavePierceResistance(string prototype, Content.Shared._Sunrise.Weapons.Enums.PierceLevel level)
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var barricade = SEntMan.SpawnEntity(prototype, coordinates);
            var pierceable = SEntMan.GetComponent<Content.Shared._Sunrise.Weapons.Components.PierceableComponent>(barricade);
            Assert.That(pierceable.Level, Is.EqualTo(level));
        });
    }

    [Test]
    public async Task UprightingTableCompletesWithoutClientDoAfterErrors()
    {
        var target = await SpawnTarget("TableFlipped");
        var table = ToServer(target);
        await Client.WaitAssertion(() =>
        {
            var verbs = CEntMan.System<Content.Client.Verbs.VerbSystem>();
            var clientTable = CEntMan.GetEntity(target);
            var unflip = verbs.GetLocalVerbs(clientTable, CPlayer, typeof(AlternativeVerb))
                .Single(verb => verb.Text == Loc.GetString("structure-flip-verb-unflip"));
            verbs.ExecuteVerb(target, unflip);
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(table), Is.True));
        await Pair.RunTicksSync(3);
    }

    [Test]
    public async Task WeldingBarricadeRepairsFractionalDamageAndStopsAtWear()
    {
        var target = await SpawnTarget("BarricadeSteel");
        var barricade = ToServer(target);
        await Server.WaitAssertion(() =>
        {
            var damage = SEntMan.System<DamageableSystem>();
            Assert.That(damage.TryChangeDamage(barricade, new DamageSpecifier(ProtoMan.Index(Blunt), 0.01f),
                ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true), Is.True);
        });
        await InteractUsing(Weld);
        await Server.WaitAssertion(() =>
        {
            var damage = SEntMan.System<DamageableSystem>().GetAllDamage(barricade);
            Assert.That(damage.DamageDict[Blunt], Is.EqualTo(FixedPoint2.Zero));
            Assert.That(damage.DamageDict[Mangleness], Is.EqualTo(FixedPoint2.New(1)));
        });
        await Interact();
        await Server.WaitAssertion(() =>
        {
            var damage = SEntMan.System<DamageableSystem>().GetAllDamage(barricade);
            Assert.That(damage.DamageDict[Mangleness], Is.EqualTo(FixedPoint2.New(1)));
        });
    }

    [Test]
    public async Task GrabbedTableRemainsVisibleUntilMovement()
    {
        NetEntity tableNet = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var table = SEntMan.SpawnEntity("Table", coordinates.Offset(new Vector2(-0.75f, 0)));
            tableNet = SEntMan.GetNetEntity(table);
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(table, ref pullEvent);
            Assert.That(pullEvent.Handled, Is.True);
            Assert.That(SEntMan.HasComponent<ActivePullingAnimationComponent>(table), Is.True);
        });
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var table = CEntMan.GetEntity(tableNet);
            Assert.That(CEntMan.EntityExists(table), Is.True);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(table).Visible, Is.True);
            Assert.That(CEntMan.HasComponent<ActivePullingAnimationComponent>(table), Is.True);
        });
        await Server.WaitAssertion(() =>
        {
            var table = SEntMan.GetEntity(tableNet);
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(table, ref pullEvent);
            Assert.That(SEntMan.HasComponent<TablePullerComponent>(SPlayer), Is.False);
            Assert.That(SEntMan.HasComponent<ActivePullingAnimationComponent>(table), Is.False);
        });
        await Pair.RunTicksSync(3);
        await Client.WaitAssertion(() =>
        {
            var table = CEntMan.GetEntity(tableNet);
            Assert.That(CEntMan.EntityExists(table), Is.True);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(table).Visible, Is.True);
            Assert.That(CEntMan.HasComponent<ActivePullingAnimationComponent>(table), Is.False);
        });
    }

    [Test]
    public async Task FlippedTableIsVisibleOnClient()
    {
        NetEntity flippedNet = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var table = SEntMan.SpawnEntity("Table", coordinates.Offset(new Vector2(-0.75f, 0)));
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(table, ref pullEvent);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, coordinates.Offset(new Vector2(0.2f, 0)));

            var query = SEntMan.EntityQueryEnumerator<FlippedStructureComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "TableFlipped")
                    flippedNet = SEntMan.GetNetEntity(uid);
            }
            Assert.That(flippedNet, Is.Not.EqualTo(default(NetEntity)));
        });
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var table = CEntMan.GetEntity(flippedNet);
            Assert.That(CEntMan.EntityExists(table), Is.True);
            var sprite = CEntMan.GetComponent<SpriteComponent>(table);
            Assert.That(sprite.Visible, Is.True);
            var state = CEntMan.System<SpriteSystem>().LayerGetRsiState((table, sprite), 0);
            Assert.That(state.Name, Does.StartWith("flipped_"));
        });
    }

    [TestCase(1f, 1f, true)]
    [TestCase(1.4f, 1.7f, false)]
    public async Task PullRangeAppliesToCratesAndTables(float crateDistance, float tableDistance, bool expected)
    {
        EntityUid crate = default;
        EntityUid table = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var target = coordinates.Offset(new Vector2(crateDistance, 0));
            crate = SEntMan.SpawnEntity("CrateGenericSteel", target);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var pulling = SEntMan.System<PullingSystem>();
            var interaction = SEntMan.System<SharedInteractionSystem>();
            if (!expected)
                Assert.That(interaction.InRangeUnobstructed((SPlayer, null), (crate, null), 1.5f), Is.True, "old crate range");
            Assert.That(pulling.CanPull(SPlayer, crate), Is.EqualTo(expected), "crate");
            SEntMan.DeleteEntity(crate);
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            table = SEntMan.SpawnEntity("Table", coordinates.Offset(new Vector2(tableDistance, 0)));
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var flippable = SEntMan.GetComponent<FlippableStructureComponent>(table);
            var flip = SEntMan.System<SharedStructureFlipSystem>();
            Assert.That(flip.CanStartTablePull((table, flippable), SPlayer), Is.EqualTo(expected), "table");
        });
    }

    [Test]
    public async Task PullingTableFlipsItWhenPlayerMoves()
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var table = SEntMan.SpawnEntity("Table", coordinates.Offset(new Vector2(-0.75f, 0)));
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(table, ref pullEvent);
            Assert.That(pullEvent.Handled, Is.True);
            Assert.That(SEntMan.HasComponent<TablePullerComponent>(SPlayer), Is.True);
            Assert.That(SEntMan.HasComponent<ActivePullingAnimationComponent>(table), Is.True);
            Assert.That(SEntMan.Deleted(table), Is.False);

            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, coordinates.Offset(new Vector2(0.01f, 0)));
            Assert.That(SEntMan.Deleted(table), Is.False);
            Assert.That(SEntMan.HasComponent<ActivePullingAnimationComponent>(table), Is.True);

            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, coordinates.Offset(new Vector2(0.2f, 0)));

            Assert.That(SEntMan.Deleted(table), Is.True);
            Assert.That(SEntMan.HasComponent<TablePullerComponent>(SPlayer), Is.False);
            var found = false;
            var query = SEntMan.EntityQueryEnumerator<FlippedStructureComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out var meta))
            {
                if (meta.EntityPrototype?.ID != "TableFlipped")
                    continue;

                found = true;
                Assert.That(SEntMan.GetComponent<TransformComponent>(uid).LocalRotation.GetCardinalDir(),
                    Is.EqualTo(new Vector2(1f, 0).ToWorldAngle().GetCardinalDir()));
            }
            Assert.That(found, Is.True);
        });
    }
    [Test]
    public async Task EveryTableVariantHasItsFlippedPrototype()
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            foreach (var id in new[]
                     {
                         "Table", "TableReinforced", "TableGlass", "TableCard", "TableReinforcedGlass",
                         "TablePlasmaGlass", "TableBrass", "TableWood", "TableCarpet", "TableStone", "TableWeb",
                         "TableXeno", "TableFancyBlue", "TableFancySkyBlue", "TableFancyCyan", "TableFancyBlack",
                         "TableFancyRed", "TableFancyPurple", "TableFancyPink", "TableFancyGreen", "TableFancyOrange",
                         "TableFancyWhite",
                     })
            {
                var table = SEntMan.SpawnEntity(id, coordinates);
                var component = SEntMan.GetComponent<FlippableStructureComponent>(table);
                Assert.That(component.FlippedPrototype?.Id, Is.EqualTo(id + "Flipped"), id);
                var flipped = SEntMan.SpawnEntity(id + "Flipped", coordinates);
                Assert.That(SEntMan.HasComponent<ProjectileCoverComponent>(flipped), Is.True, id);
            }
        });
    }

    [Test]
    public async Task CoverRespectsChanceDistanceAndDirectTarget()
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var cover = SEntMan.SpawnEntity("BarricadeSteel", coordinates);
            var projectile = SEntMan.SpawnEntity("BulletPistol", coordinates);
            var component = SEntMan.GetComponent<ProjectileCoverComponent>(cover);
            var system = SEntMan.System<SharedProjectileCoverSystem>();

            system.SetBlockChance((cover, component), 0f);
            Assert.That(system.IsShotStopped(cover, projectile, SPlayer, distance: 4f), Is.False);
            system.SetBlockChance((cover, component), 1f);
            Assert.That(system.IsShotStopped(cover, projectile, SPlayer, distance: 4f), Is.True);
            Assert.That(system.IsShotStopped(cover, projectile, SPlayer, distance: 1f), Is.False);
            Assert.That(system.IsShotStopped(cover, projectile, SPlayer, distance: 1f, aimedAt: cover), Is.True);
        });
    }

    [TestCase("Table", "TableFlipped")]
    [TestCase("TableWood", "TableWoodFlipped")]
    [TestCase("TableCarpet", "TableCarpetFlipped")]
    public async Task TableCanFlipAndReturnUpright(string uprightId, string flippedId)
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var table = SEntMan.SpawnEntity(uprightId, coordinates);
            var flip = SEntMan.System<SharedStructureFlipSystem>();
            var damage = SEntMan.System<DamageableSystem>();
            Assert.That(damage.TryChangeDamage(table, new DamageSpecifier(ProtoMan.Index(Blunt), 5),
                ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true), Is.True);
            var before = damage.GetTotalDamage((table, SEntMan.GetComponent<DamageableComponent>(table)));
            var component = SEntMan.GetComponent<FlippableStructureComponent>(table);
            Assert.That(flip.TryFlip((table, component), SPlayer), Is.True);

            EntityUid? flipped = null;
            var query = SEntMan.EntityQueryEnumerator<FlippedStructureComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == flippedId)
                    flipped = uid;
            }

            Assert.That(flipped, Is.Not.Null, flippedId);
            var flippedComponent = SEntMan.GetComponent<FlippedStructureComponent>(flipped!.Value);
            Assert.That(SEntMan.HasComponent<ProjectileCoverComponent>(flipped.Value), Is.True);
            Assert.That(damage.GetTotalDamage((flipped.Value, SEntMan.GetComponent<DamageableComponent>(flipped.Value))), Is.EqualTo(before));
            Assert.That(flip.TryUnflip((flipped.Value, flippedComponent), SPlayer), Is.True);
        });
    }

    [TestCase("TableCarpetFlipped")]
    [TestCase("TableFancyBlueFlipped")]
    [TestCase("TableFancySkyBlueFlipped")]
    [TestCase("TableFancyCyanFlipped")]
    [TestCase("TableFancyBlackFlipped")]
    [TestCase("TableFancyRedFlipped")]
    [TestCase("TableFancyPurpleFlipped")]
    [TestCase("TableFancyPinkFlipped")]
    [TestCase("TableFancyGreenFlipped")]
    [TestCase("TableFancyOrangeFlipped")]
    [TestCase("TableFancyWhiteFlipped")]
    public async Task DamagedFlippedCoveredTableStaysFlipped(string prototype)
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var table = SEntMan.SpawnEntity(prototype, coordinates);
            var damage = SEntMan.System<DamageableSystem>();
            Assert.That(damage.TryChangeDamage(table, new DamageSpecifier(ProtoMan.Index(Blunt), 1),
                ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true), Is.True);

            var found = false;
            var query = SEntMan.EntityQueryEnumerator<FlippedStructureComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out var meta))
            {
                if (meta.EntityPrototype?.ID != "TableWoodFlipped")
                    continue;

                found = true;
                Assert.That(SEntMan.GetComponent<TransformComponent>(uid).Coordinates, Is.EqualTo(coordinates));
            }
            Assert.That(found, Is.True, prototype);
        });
    }
}
