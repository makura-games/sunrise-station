using System.Collections.Generic;
using System.Numerics;
using Content.Client.Verbs;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Doors.Systems;
using Content.Shared.Verbs;
using Content.Shared.Wall;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Depth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.IntegrationTests.Tests._Sunrise.Verbs;

public sealed class WallOcclusionTest : InteractionTest
{
    private bool Hidden(EntityUid uid, MenuVisibility visibility = MenuVisibility.Default)
    {
        // При клике с соседнего тайла сама стена может отсутствовать в списке.
        var entries = new List<EntityUid> { uid };
        CEntMan.System<VerbSystem>().FilterOccludedWallTileEntities(entries, visibility);
        return entries.Count == 0;
    }

    private EntityUid PrepareSprite(NetEntity item)
    {
        var uid = ToClient(item);
        var sprites = CEntMan.System<SpriteSystem>();
        sprites.SetScale(uid, new Vector2(0.75f));
        return uid;
    }

    [Test]
    public async Task WallCoverage()
    {
        var item = await Spawn("FloorDrain");
        await Spawn("WallSolid");
        await Client.WaitAssertion(() =>
        {
            var uid = PrepareSprite(item);
            Assert.That(Hidden(uid), Is.True);
            Assert.That(Hidden(uid, MenuVisibility.NoFov), Is.False);
            var sprites = CEntMan.System<SpriteSystem>();
            sprites.SetOffset(uid, new Vector2(0.4f, 0));
            Assert.That(Hidden(uid), Is.False);
            sprites.SetOffset(uid, Vector2.Zero);
            sprites.SetDrawDepth(uid, (int) Depth.Items);
            Assert.That(Hidden(uid), Is.False);
            sprites.SetDrawDepth(uid, (int) Depth.FloorObjects);
            CEntMan.EnsureComponent<WallMountComponent>(uid);
            Assert.That(Hidden(uid), Is.False);
        });
    }

    [Test]
    public async Task RotatedGrid()
    {
        var item = await Spawn("FloorDrain");
        var wall = await Spawn("WallSolid");
        await Server.WaitPost(() =>
        {
            var grid = SEntMan.GetComponent<TransformComponent>(ToServer(wall)).GridUid!.Value;
            SEntMan.System<SharedTransformSystem>().SetLocalRotation(grid, Angle.FromDegrees(45));
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var uid = PrepareSprite(item);
            var transform = CEntMan.System<SharedTransformSystem>();
            Assert.That(transform.GetWorldRotation(ToClient(wall)).Degrees, Is.EqualTo(45).Within(0.01));
            Assert.That(Hidden(uid), Is.True);
        });
    }

    [Test]
    public async Task DiagonalWall()
    {
        var item = await Spawn("FloorDrain");
        await Spawn("WallMiningDiagonal");
        await Client.WaitAssertion(() =>
        {
            var uid = PrepareSprite(item);
            Assert.That(Hidden(uid), Is.False);
            var sprites = CEntMan.System<SpriteSystem>();
            sprites.SetScale(uid, new Vector2(0.2f));
            sprites.SetOffset(uid, new Vector2(0.25f, -0.25f));
            Assert.That(Hidden(uid), Is.True);
        });
    }

    [Test]
    public async Task WallWithoutOccluder()
    {
        var item = await Spawn("FloorDrain");
        await Spawn("WallSolidDiagonal");
        await Client.WaitAssertion(() => Assert.That(Hidden(PrepareSprite(item)), Is.False));
    }

    [Test]
    public async Task SecretDoorCloses()
    {
        var item = await Spawn("FloorDrain");
        var door = await Spawn("SolidSecretDoor");
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedDoorSystem>().TryOpen(ToServer(door)), Is.True));
        await RunSeconds(1.5f);
        await Client.WaitAssertion(() => Assert.That(Hidden(PrepareSprite(item)), Is.False));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedDoorSystem>().TryClose(ToServer(door)), Is.True));
        await RunSeconds(1.5f);
        await Client.WaitAssertion(() =>
        {
            var uid = PrepareSprite(item);
            var entries = new List<EntityUid> { uid, ToClient(door) };
            var removed = new List<EntityUid>();
            CEntMan.System<VerbSystem>().FilterOccludedWallTileEntities(entries, MenuVisibility.Default, removed.Add);
            Assert.That(entries, Is.EqualTo(new[] { ToClient(door) }));
            Assert.That(removed, Is.EqualTo(new[] { uid }));
        });
    }
}
