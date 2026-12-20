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
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Client.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Structures;

public sealed class CoverAndFlipTests : InteractionTest
{
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<DamageTypePrototype> Mangleness = "Mangleness";

    [TestCase("BarricadeSteelFrame")]
    [TestCase("BarricadeSandbagsFrame")]
    [TestCase("BarricadeSteelSandFrame")]
    [TestCase("BarricadeWood")]
    [TestCase("BarricadeSteel")]
    [TestCase("BarricadeSandbags")]
    [TestCase("BarricadeSteelSand")]
    public async Task BarricadesBlockCrawlingButAllowClimbing(string prototype)
    {
        var target = await SpawnTarget(prototype);
        var barricade = ToServer(target);
        await Server.WaitAssertion(() =>
        {
            var fixture = SEntMan.GetComponent<Robust.Shared.Physics.FixturesComponent>(barricade).Fixtures["fix1"];
            Assert.That(fixture.CollisionLayer & (int) Content.Shared.Physics.CollisionGroup.LowImpassable, Is.Not.Zero);
            Assert.That(SEntMan.HasComponent<Content.Shared.Climbing.Components.ClimbableComponent>(barricade), Is.True);
        });
    }

    [Test]
    public async Task SandbagCrateContainsTwentyFourBags()
    {
        var target = await SpawnTarget("CrateSecuritySandbags");
        var crate = ToServer(target);
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<Robust.Shared.Containers.SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(crate, "entity_storage", out var storage), Is.True);
            var stacks = SEntMan.System<Content.Shared.Stacks.SharedStackSystem>();
            Assert.That(storage!.ContainedEntities.Sum(item => stacks.GetCount(item)), Is.EqualTo(24));
        });
    }

    [Test]
    public async Task ReinforcedBarricadeSurvivesSteelDestructionThreshold()
    {
        var target = await SpawnTarget("BarricadeSteelSand");
        var barricade = ToServer(target);
        await Server.WaitAssertion(() =>
        {
            var damage = SEntMan.System<DamageableSystem>();
            Assert.That(damage.TryChangeDamage(barricade, new DamageSpecifier(ProtoMan.Index(Blunt), 200),
                ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true), Is.True);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(barricade), Is.False);
            var damage = SEntMan.System<DamageableSystem>();
            Assert.That(damage.TryChangeDamage(barricade, new DamageSpecifier(ProtoMan.Index(Blunt), 149),
                ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true), Is.True);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(barricade), Is.False);
            var damage = SEntMan.System<DamageableSystem>();
            Assert.That(damage.TryChangeDamage(barricade, new DamageSpecifier(ProtoMan.Index(Blunt), 1),
                ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true), Is.True);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(barricade), Is.True));
    }

    [TestCase("BarricadeSteel")]
    [TestCase("BarricadeSteelSandFrame")]
    public async Task SteelBarricadesStillBreakAtTwoHundredDamage(string prototype)
    {
        var target = await SpawnTarget(prototype);
        var barricade = ToServer(target);
        await Server.WaitAssertion(() =>
        {
            var damage = SEntMan.System<DamageableSystem>();
            Assert.That(damage.TryChangeDamage(barricade, new DamageSpecifier(ProtoMan.Index(Blunt), 199),
                ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true), Is.True);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(barricade), Is.False);
            var damage = SEntMan.System<DamageableSystem>();
            Assert.That(damage.TryChangeDamage(barricade, new DamageSpecifier(ProtoMan.Index(Blunt), 1),
                ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true), Is.True);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(barricade), Is.True));
    }

    [Test]
    public async Task PullingFlippedTableStartsUprightingWithoutMovement()
    {
        var target = await SpawnTarget("TableFlipped");
        var table = ToServer(target);
        await Server.WaitAssertion(() =>
        {
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(table, ref pullEvent);
            Assert.That(pullEvent.Handled, Is.True);
        });
        await RunSeconds(2f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(table), Is.False));
        await RunSeconds(1.3f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(table), Is.True));
    }

    [Test]
    public async Task PullingFlippedVendingMachineStartsUprightingWithoutMovement()
    {
        await SetTile(Plating, TargetCoords, MapData.Grid);
        var target = await SpawnTarget("VendingMachineCola");
        var machine = ToServer(target);
        await Server.WaitAssertion(() =>
        {
            var xform = SEntMan.GetComponent<TransformComponent>(machine);
            if (!xform.Anchored)
                Assert.That(Transform.AnchorEntity(machine, xform), Is.True);
            var flip = SEntMan.System<SharedStructureFlipSystem>();
            var flippable = SEntMan.GetComponent<FlippableStructureComponent>(machine);
            Assert.That(flip.TryFlip((machine, flippable), SPlayer), Is.True);
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(machine, ref pullEvent);
            Assert.That(pullEvent.Handled, Is.True);
        });
        await RunSeconds(5f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<FlippedStructureComponent>(machine), Is.True));
        await RunSeconds(1.3f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<FlippedStructureComponent>(machine), Is.False));
    }

    [Test]
    public async Task PullCanFlipTableImmediately()
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var table = SEntMan.SpawnEntity("Table", coordinates.Offset(new Vector2(-0.75f, 0)));
            var flippable = SEntMan.GetComponent<FlippableStructureComponent>(table);
            Assert.That(flippable.PullImmediateChance, Is.EqualTo(0.75f));
            flippable.PullImmediateChance = 1f;
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(table, ref pullEvent);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, coordinates.Offset(new Vector2(0.2f, 0)));
            Assert.That(SEntMan.Deleted(table), Is.True);
            Assert.That(SEntMan.HasComponent<TablePullerComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task PulledVendingMachineCrushesOthersWithoutExtendingFixture()
    {
        await SetTile(Plating, TargetCoords, MapData.Grid);
        var nextTile = SEntMan.GetNetCoordinates(SEntMan.GetCoordinates(TargetCoords).Offset(new Vector2(1f, 0)));
        await SetTile(Plating, nextTile, MapData.Grid);
        EntityUid machine = default;
        EntityUid actor = default;
        EntityUid victim1 = default;
        EntityUid victim2 = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            machine = SEntMan.SpawnEntity("VendingMachineCola", coordinates.Offset(new Vector2(1f, 0)));
            actor = SEntMan.SpawnEntity("MobHuman", coordinates.Offset(new Vector2(1.7f, 0)));
            victim1 = SEntMan.SpawnEntity("MobHuman", coordinates.Offset(new Vector2(2f, -0.3f)));
            victim2 = SEntMan.SpawnEntity("MobHuman", coordinates.Offset(new Vector2(2f, 0.3f)));
            var xform = SEntMan.GetComponent<TransformComponent>(machine);
            if (!xform.Anchored)
                Assert.That(Transform.AnchorEntity(machine, xform), Is.True);
            SEntMan.GetComponent<FlippableStructureComponent>(machine).PullImmediateChance = 1f;
            var actorPosition = SEntMan.GetComponent<TransformComponent>(actor).Coordinates;
            var pullEvent = new TablePullAttemptEvent(actor);
            SEntMan.EventBus.RaiseLocalEvent(machine, ref pullEvent);
            Assert.That(pullEvent.Handled, Is.True);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(actor, actorPosition.Offset(new Vector2(0.2f, 0)));

            Assert.That(SEntMan.HasComponent<FlippedStructureComponent>(machine), Is.True);
            var fixtures = SEntMan.GetComponent<Robust.Shared.Physics.FixturesComponent>(machine);
            var shape = (Robust.Shared.Physics.Collision.Shapes.PolygonShape) fixtures.Fixtures["fix1"].Shape;
            Assert.That(shape.Vertices.Max(vertex => vertex.X), Is.LessThan(0.5f));
            Assert.That(SEntMan.HasComponent<Content.Shared._Sunrise.Structures.Flip.CrushedAppearanceComponent>(victim1), Is.True);
            Assert.That(SEntMan.HasComponent<Content.Shared._Sunrise.Structures.Flip.CrushedAppearanceComponent>(victim2), Is.True);
            Assert.That(SEntMan.HasComponent<Content.Shared._Sunrise.Structures.Flip.CrushedAppearanceComponent>(actor), Is.False);
            var flipped = SEntMan.GetComponent<FlippedStructureComponent>(machine);
            Assert.That(SEntMan.System<SharedStructureFlipSystem>().TryUnflip((machine, flipped), actor), Is.True);
            shape = (Robust.Shared.Physics.Collision.Shapes.PolygonShape) fixtures.Fixtures["fix1"].Shape;
            Assert.That(shape.Vertices.Max(vertex => vertex.X), Is.LessThan(0.5f));
        });
    }

    [Test]
    public async Task VendingMachineCannotFallIntoWall()
    {
        await SetTile(Plating, TargetCoords, MapData.Grid);
        var nextTile = SEntMan.GetNetCoordinates(SEntMan.GetCoordinates(TargetCoords).Offset(new Vector2(1f, 0)));
        await SetTile(Plating, nextTile, MapData.Grid);
        EntityUid machine = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            machine = SEntMan.SpawnEntity("VendingMachineCola", coordinates.Offset(new Vector2(1f, 0)));
            var wall = SEntMan.SpawnEntity("WallSolid", coordinates.Offset(new Vector2(2f, 0)));
            var machineXform = SEntMan.GetComponent<TransformComponent>(machine);
            var wallXform = SEntMan.GetComponent<TransformComponent>(wall);
            if (!machineXform.Anchored)
                Assert.That(Transform.AnchorEntity(machine, machineXform), Is.True);
            if (!wallXform.Anchored)
                Assert.That(Transform.AnchorEntity(wall, wallXform), Is.True);
            SEntMan.GetComponent<FlippableStructureComponent>(machine).PullImmediateChance = 1f;
        });
        await RunTicks(3);
        await Server.WaitPost(() =>
        {
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(machine, ref pullEvent);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TablePullerComponent>(SPlayer).Table, Is.EqualTo(machine));
        });
        await Server.WaitPost(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, coordinates.Offset(new Vector2(0.2f, 0)));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<FlippedStructureComponent>(machine), Is.False);
            Assert.That(SEntMan.HasComponent<TablePullerComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task PulledVendingMachineKeepsSpriteOffsetAndFixtureOnClient()
    {
        await SetTile(Plating, TargetCoords, MapData.Grid);
        var target = await SpawnTarget("VendingMachineCola");
        var machine = ToServer(target);
        var originalOffset = Vector2.Zero;
        var anchored = false;
        await Client.WaitAssertion(() =>
            originalOffset = CEntMan.GetComponent<SpriteComponent>(CEntMan.GetEntity(target)).Offset);
        await Server.WaitPost(() =>
        {
            var xform = SEntMan.GetComponent<TransformComponent>(machine);
            anchored = xform.Anchored || Transform.AnchorEntity(machine, xform);
            SEntMan.GetComponent<FlippableStructureComponent>(machine).PullImmediateChance = 1f;
            var position = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(machine, ref pullEvent);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, position.Offset(new Vector2(0.2f, 0)));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(anchored, Is.True);
            Assert.That(SEntMan.HasComponent<FlippedStructureComponent>(machine), Is.True);
        });
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var uid = CEntMan.GetEntity(target);
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
            Assert.That(sprite.Offset, Is.EqualTo(originalOffset));
            var fixtures = CEntMan.GetComponent<Robust.Shared.Physics.FixturesComponent>(uid);
            var shape = (Robust.Shared.Physics.Collision.Shapes.PolygonShape) fixtures.Fixtures["fix1"].Shape;
            Assert.That(shape.Vertices.Max(vertex => vertex.X), Is.LessThan(0.5f));
        });
        await Server.WaitPost(() =>
        {
            var flipped = SEntMan.GetComponent<FlippedStructureComponent>(machine);
            SEntMan.System<SharedStructureFlipSystem>().TryUnflip((machine, flipped), SPlayer);
        });
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<FlippedStructureComponent>(machine), Is.False));
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var uid = CEntMan.GetEntity(target);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(uid).Offset, Is.EqualTo(originalOffset));
            var fixtures = CEntMan.GetComponent<Robust.Shared.Physics.FixturesComponent>(uid);
            var shape = (Robust.Shared.Physics.Collision.Shapes.PolygonShape) fixtures.Fixtures["fix1"].Shape;
            Assert.That(shape.Vertices.Max(vertex => vertex.X), Is.LessThan(0.5f));
        });
    }

    [TestCase(1f, 0f)]
    [TestCase(0f, 1f)]
    public async Task PulledVendingMachineKeepsFixtureOnBothAxes(float x, float y)
    {
        var direction = new Vector2(x, y);
        EntityCoordinates playerPosition = default;
        await Server.WaitAssertion(() => playerPosition = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
        var machinePosition = playerPosition.Offset(-direction);
        await SetTile(Plating, SEntMan.GetNetCoordinates(machinePosition), MapData.Grid);
        await Server.WaitAssertion(() =>
        {
            var machine = SEntMan.SpawnEntity("VendingMachineCola", machinePosition);
            var xform = SEntMan.GetComponent<TransformComponent>(machine);
            if (!xform.Anchored)
                Assert.That(Transform.AnchorEntity(machine, xform), Is.True);
            SEntMan.GetComponent<FlippableStructureComponent>(machine).PullImmediateChance = 1f;
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(machine, ref pullEvent);
            Assert.That(pullEvent.Handled, Is.True);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, playerPosition.Offset(direction * 0.2f));
            Assert.That(SEntMan.HasComponent<FlippedStructureComponent>(machine), Is.True);
            var fixtures = SEntMan.GetComponent<Robust.Shared.Physics.FixturesComponent>(machine);
            var shape = (Robust.Shared.Physics.Collision.Shapes.PolygonShape) fixtures.Fixtures["fix1"].Shape;
            Assert.That(shape.Vertices.Min(vertex => vertex.X), Is.EqualTo(-0.45f).Within(0.001f));
            Assert.That(shape.Vertices.Max(vertex => vertex.X), Is.EqualTo(0.45f).Within(0.001f));
            Assert.That(shape.Vertices.Min(vertex => vertex.Y), Is.EqualTo(-0.32f).Within(0.001f));
            Assert.That(shape.Vertices.Max(vertex => vertex.Y), Is.EqualTo(0.32f).Within(0.001f));
        });
    }

    [TestCase(6f, true)]
    [TestCase(5f, false)]
    public async Task VendingMachineRespondsToCollisionSpeed(float speed, bool shouldFlip)
    {
        await SetTile(Plating, TargetCoords, MapData.Grid);
        await AddGravity();
        EntityUid machine = default;
        EntityUid victim = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            machine = SEntMan.SpawnEntity("VendingMachineCola", coordinates.Offset(new Vector2(1f, 0)));
            victim = SEntMan.SpawnEntity("MobHuman", coordinates);
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            var throwing = SEntMan.System<Content.Shared.Throwing.ThrowingSystem>();
            Assert.That(throwing.TryThrow(victim, new Vector2(3f, 0), speed, recoil: false), Is.True);
        });
        await RunSeconds(1f);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<FlippedStructureComponent>(machine), Is.EqualTo(shouldFlip)));
    }

    [Test]
    public async Task BulletDoesNotToppleVendingMachine()
    {
        await SetTile(Plating, TargetCoords, MapData.Grid);
        EntityUid machine = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            machine = SEntMan.SpawnEntity("VendingMachineCola", coordinates.Offset(new Vector2(1f, 0)));
            SEntMan.RemoveComponent<Content.Shared._Sunrise.Weapons.Components.RicochetableComponent>(machine);
            var bullet = SEntMan.SpawnEntity("BulletPistol", coordinates);
            SEntMan.System<Robust.Shared.Physics.Systems.SharedPhysicsSystem>().SetLinearVelocity(bullet, new Vector2(20f, 0));
        });
        await RunSeconds(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<FlippedStructureComponent>(machine), Is.False);
            var damage = SEntMan.GetComponent<DamageableComponent>(machine);
            Assert.That(SEntMan.System<DamageableSystem>().GetTotalDamage((machine, damage)), Is.GreaterThan(FixedPoint2.Zero));
        });
    }

    [Test]
    public async Task VendingMachineCrushTemporarilySquashesVictim()
    {
        await AddGravity();
        NetEntity victimNet = default;
        EntityUid machine = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            machine = SEntMan.SpawnEntity("VendingMachineCola", coordinates.Offset(new Vector2(1f, 0)));
            var victim = SEntMan.SpawnEntity("MobHuman", coordinates);
            SEntMan.System<Content.Server.Sprite.ScaleVisualsSystem>().SetSpriteScale(victim, new Vector2(1.25f, 0.75f));
            victimNet = SEntMan.GetNetEntity(victim);
        });
        await Pair.RunTicksSync(5);
        Vector2 originalScale = default;
        Vector2 originalOffset = default;
        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(CEntMan.GetEntity(victimNet));
            originalScale = sprite.Scale;
            originalOffset = sprite.Offset;
        });
        await Server.WaitAssertion(() =>
        {
            var flippable = SEntMan.GetComponent<FlippableStructureComponent>(machine);
            flippable.CrushVisualDuration = TimeSpan.FromSeconds(15);
            SEntMan.System<SharedStructureFlipSystem>().ToppleOnto((machine, flippable), SEntMan.GetEntity(victimNet));
        });
        await RunSeconds(0.5f);
        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(CEntMan.GetEntity(victimNet));
            Assert.That(sprite.Scale.X, Is.EqualTo(originalScale.X * 1.4f).Within(0.001f));
            Assert.That(sprite.Scale.Y, Is.EqualTo(originalScale.Y * 0.4f).Within(0.001f));
            Assert.That(sprite.Offset.Y, Is.EqualTo(originalOffset.Y - 0.25f).Within(0.12f));
        });
        await RunSeconds(4.5f);
        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(CEntMan.GetEntity(victimNet));
            Assert.That(sprite.Scale.X, Is.EqualTo(originalScale.X * 1.4f).Within(0.001f));
            Assert.That(sprite.Scale.Y, Is.EqualTo(originalScale.Y * 0.4f).Within(0.001f));
        });
        await RunSeconds(10.2f);
        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(CEntMan.GetEntity(victimNet));
            Assert.That(sprite.Scale, Is.EqualTo(originalScale));
            Assert.That(sprite.Offset.Y, Is.EqualTo(originalOffset.Y).Within(0.12f));
        });
    }

    [Test]
    public async Task VendingMachineCrushPersistsWhenVictimRecovers()
    {
        await AddGravity();
        NetEntity victimNet = default;
        EntityUid machine = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            machine = SEntMan.SpawnEntity("VendingMachineCola", coordinates.Offset(new Vector2(1f, 0)));
            var victim = SEntMan.SpawnEntity("MobHuman", coordinates);
            victimNet = SEntMan.GetNetEntity(victim);
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            var victim = SEntMan.GetEntity(victimNet);
            var flippable = SEntMan.GetComponent<FlippableStructureComponent>(machine);
            SEntMan.System<SharedStructureFlipSystem>().ToppleOnto((machine, flippable), victim);
            Assert.That(SEntMan.HasComponent<Content.Shared.Stunnable.KnockedDownComponent>(victim), Is.True);
        });
        await RunSeconds(0.5f);
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.HasComponent<Content.Shared._Sunrise.Structures.Flip.CrushedAppearanceComponent>(CEntMan.GetEntity(victimNet)), Is.True));
        await Server.WaitAssertion(() =>
            SEntMan.RemoveComponent<Content.Shared.Stunnable.KnockedDownComponent>(SEntMan.GetEntity(victimNet)));
        await RunSeconds(0.3f);
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.HasComponent<Content.Shared._Sunrise.Structures.Flip.CrushedAppearanceComponent>(CEntMan.GetEntity(victimNet)), Is.True));
    }

    [Test]
    public async Task PullingAnchoredVendingMachineTakesThreeSeconds()
    {
        await SetTile(Plating, TargetCoords, MapData.Grid);
        var target = await SpawnTarget("VendingMachineCola");
        var machine = ToServer(target);
        await Server.WaitAssertion(() =>
        {
            var xform = SEntMan.GetComponent<TransformComponent>(machine);
            if (!xform.Anchored)
                Assert.That(Transform.AnchorEntity(machine, xform), Is.True);
            SEntMan.GetComponent<FlippableStructureComponent>(machine).PullImmediateChance = 0f;
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(machine, ref pullEvent);
            Assert.That(pullEvent.Handled, Is.True);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, coordinates.Offset(new Vector2(0.2f, 0)));
            Assert.That(SEntMan.HasComponent<FlippedStructureComponent>(machine), Is.False);
        });
        await RunSeconds(0.1f);
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, coordinates.Offset(new Vector2(-0.4f, 0)));
        });
        await RunSeconds(2.4f);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<FlippedStructureComponent>(machine), Is.False));
        await RunSeconds(0.8f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<FlippedStructureComponent>(machine), Is.True);
            Assert.That(SEntMan.HasComponent<TablePullerComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task UnanchoredVendingMachineDoesNotInterceptPull()
    {
        var target = await SpawnTarget("VendingMachineCola");
        var machine = ToServer(target);
        await Server.WaitAssertion(() =>
        {
            var xform = SEntMan.GetComponent<TransformComponent>(machine);
            if (xform.Anchored)
                Transform.Unanchor(machine, xform);
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(machine, ref pullEvent);
            Assert.That(pullEvent.Handled, Is.False);
            Assert.That(SEntMan.HasComponent<TablePullerComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task ReleasingPullCancelsTableFlip()
    {
        var target = await SpawnTarget("Table");
        var table = ToServer(target);
        await Server.WaitPost(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            SEntMan.GetComponent<FlippableStructureComponent>(table).PullImmediateChance = 0f;
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(table, ref pullEvent);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, coordinates.Offset(new Vector2(0.2f, 0)));
        });
        await Server.WaitAssertion(() =>
        {
            var puller = SEntMan.GetComponent<TablePullerComponent>(SPlayer);
            Assert.That(puller.Table, Is.EqualTo(table));
            Assert.That(puller.FlipDoAfter, Is.Not.Null);
            Assert.That(puller.FlipDoAfter!.Value.Uid, Is.EqualTo(SPlayer));
        });
        await Server.WaitPost(() =>
        {
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(table, ref pullEvent);
        });
        await RunSeconds(1.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(table), Is.False);
            Assert.That(SEntMan.HasComponent<TablePullerComponent>(SPlayer), Is.False);
            Assert.That(SEntMan.HasComponent<ActivePullingAnimationComponent>(table), Is.False);
        });
    }

    [Test]
    public async Task FlippedVendingMachineDisablesPowerAndBecomesCover()
    {
        var target = await SpawnTarget("VendingMachineCola");
        var machine = ToServer(target);
        await Server.WaitAssertion(() =>
        {
            var flip = SEntMan.System<SharedStructureFlipSystem>();
            var receiver = SEntMan.GetComponent<Content.Server.Power.Components.ApcPowerReceiverComponent>(machine);
            var powerWasDisabled = receiver.PowerDisabled;
            var fixture = SEntMan.GetComponent<Robust.Shared.Physics.FixturesComponent>(machine).Fixtures["fix1"];
            var uprightLayer = fixture.CollisionLayer;

            var flippable = SEntMan.GetComponent<FlippableStructureComponent>(machine);
            Assert.That(flip.TryFlip((machine, flippable), SPlayer), Is.True);
            Assert.That(receiver.PowerDisabled, Is.True);
            Assert.That(SEntMan.HasComponent<ProjectileCoverComponent>(machine), Is.True);
            Assert.That(SEntMan.HasComponent<Content.Shared.Climbing.Components.ClimbableComponent>(machine), Is.True);
            Assert.That(fixture.CollisionLayer & (int) Content.Shared.Physics.CollisionGroup.LowImpassable, Is.Not.Zero);
            var flipped = SEntMan.GetComponent<FlippedStructureComponent>(machine);
            Assert.That(flip.TryUnflip((machine, flipped), SPlayer), Is.True);
            Assert.That(receiver.PowerDisabled, Is.EqualTo(powerWasDisabled));
            Assert.That(fixture.CollisionLayer, Is.EqualTo(uprightLayer));
            Assert.That(SEntMan.HasComponent<ProjectileCoverComponent>(machine), Is.False);
            Assert.That(SEntMan.HasComponent<Content.Shared.Climbing.Components.ClimbableComponent>(machine), Is.False);
        });
    }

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
            Assert.That(damage.DamageDict[Mangleness], Is.EqualTo(FixedPoint2.New(5)));
        });
        await Interact();
        await Server.WaitAssertion(() =>
        {
            var damage = SEntMan.System<DamageableSystem>().GetAllDamage(barricade);
            Assert.That(damage.DamageDict[Mangleness], Is.EqualTo(FixedPoint2.New(5)));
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
            SEntMan.GetComponent<FlippableStructureComponent>(table).PullImmediateChance = 0f;
            var pullEvent = new TablePullAttemptEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(table, ref pullEvent);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, coordinates.Offset(new Vector2(0.2f, 0)));
            Assert.That(SEntMan.Deleted(table), Is.False);
        });
        await RunSeconds(0.1f);
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, coordinates.Offset(new Vector2(0.35f, 0)));
        });
        await RunSeconds(1.2f);
        await Server.WaitAssertion(() =>
        {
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
        EntityUid table = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            table = SEntMan.SpawnEntity("Table", coordinates.Offset(new Vector2(-0.75f, 0)));
            SEntMan.GetComponent<FlippableStructureComponent>(table).PullImmediateChance = 0f;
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
            Assert.That(SEntMan.Deleted(table), Is.False);
        });
        await RunSeconds(1.2f);
        await Server.WaitAssertion(() =>
        {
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
            SEntMan.System<SharedTransformSystem>().SetCoordinates(projectile, coordinates.Offset(new Vector2(1f, 0)));
            system.ResetProjectileOrigin(projectile);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, coordinates.Offset(new Vector2(3f, 0)));
            Assert.That(system.IsShotStopped(cover, projectile, SPlayer), Is.False);
            Assert.That(Content.Shared._Starlight.Random.DeterministicRandom.Roll(-705040444), Is.LessThan(1f));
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
            if (uprightId != "TableCarpet")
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

public sealed class ProjectileShelterReviewTests : InteractionTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: TestProjectileBlacklistCover
  parent: BarricadeSteel
  components:
  - type: ProjectileCover
    blacklist:
      components:
      - Projectile
";

    [Test]
    public async Task ShelterMustBeOnShotSegmentAndAcceptProjectile()
    {
        await AddGravity();
        EntityUid projectile = default;
        EntityUid validCover = default;
        EntityUid victim = default;
        await Server.WaitPost(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            victim = SEntMan.SpawnEntity("MobHuman", coordinates);
            SEntMan.System<Content.Shared.Stunnable.SharedStunSystem>().TryKnockdown(victim, TimeSpan.FromSeconds(10), force: true);
            projectile = SEntMan.SpawnEntity("BulletPistol", coordinates.Offset(new Vector2(-0.75f, 0)));
            SEntMan.SpawnEntity("TestProjectileBlacklistCover", coordinates.Offset(new Vector2(-0.5f, 0)));
            validCover = SEntMan.SpawnEntity("BarricadeSteel", coordinates.Offset(new Vector2(-1.35f, 0)));
            var coverSystem = SEntMan.System<SharedProjectileCoverSystem>();
            coverSystem.ResetProjectileOrigin(projectile);
            coverSystem.SetBlockChance((validCover, SEntMan.GetComponent<ProjectileCoverComponent>(validCover)), 0f);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedProjectileCoverSystem>().IsTargetProtected(projectile, victim, null, Vector2.UnitX), Is.False));

        await Server.WaitPost(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(victim).Coordinates;
            SEntMan.System<SharedTransformSystem>().SetCoordinates(validCover, coordinates.Offset(new Vector2(-0.25f, 0)));
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<SharedProjectileCoverSystem>();
            Assert.That(SEntMan.System<Content.Shared.Standing.StandingStateSystem>().IsDown(victim), Is.True);
            Assert.That(system.GetShelters(victim, Vector2.UnitX), Does.Contain(validCover));
            Assert.That(system.IsTargetProtected(projectile, victim, null, Vector2.UnitX), Is.True);
        });
    }
}
