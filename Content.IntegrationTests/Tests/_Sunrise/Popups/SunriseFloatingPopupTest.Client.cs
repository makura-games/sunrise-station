#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.MainMenu;
using Content.Client.Gameplay;
using Content.Shared.GameTicking;
using Content.Shared.FixedPoint;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using ClientOverlay = Content.Client._Sunrise.Popups.SunriseFloatingPopupOverlay;
using Content.Shared._Sunrise.Popups;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using ClientPopups = Content.Client._Sunrise.Popups.SunriseFloatingPopupSystem;

namespace Content.IntegrationTests.Tests._Sunrise.Popups;

public sealed partial class SunriseFloatingPopupTest
{
    [Test]
    public async Task ThreeRowsShareLifetime()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popups = client.System<ClientPopups>();
        EntityUid source = default;
        await client.WaitPost(() =>
        {
            source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            ReceivePopup(client.EntMan, source, TestEntries());
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.Groups, Has.Count.EqualTo(1));
            Assert.That(popups.Groups[0].Rows, Has.Count.EqualTo(3));
            Assert.That(popups.Groups[0].Rows[0].Text, Is.EqualTo("-5"));
            Assert.That(popups.Groups[0].Rows[1].Text, Is.EqualTo("-3.3"));
            Assert.That(popups.Groups[0].Rows[2].Text, Is.EqualTo("2.5"));
        });
        await client.WaitPost(() => popups.FrameUpdate(0.95f));
        await client.WaitAssertion(() => Assert.That(popups.Groups[0].Rows, Has.Count.EqualTo(3)));
        await client.WaitPost(() => popups.FrameUpdate(0.96f));
        await client.WaitAssertion(() => Assert.That(popups.Groups, Is.Empty));
        await client.WaitPost(() => client.EntMan.DeleteEntity(source));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NewGroupMovesOlderRowsUp()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popups = client.System<ClientPopups>();
        EntityUid source = default;
        await client.WaitPost(() =>
        {
            source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            ReceivePopup(client.EntMan, source, TestEntries());
            ReceivePopup(client.EntMan, source, TestEntries());
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.Groups, Has.Count.EqualTo(2));
            Assert.That(popups.Groups[0].TargetOffset, Is.EqualTo(3 * ClientPopups.RowStride));
            Assert.That(popups.Groups[0].Offset, Is.LessThan(popups.Groups[0].TargetOffset));
            Assert.That(popups.Groups[1].TargetOffset, Is.Zero);
            Assert.That(popups.Groups[1].IsRowVisible(0), Is.False);
        });
        await client.WaitPost(() => popups.FrameUpdate(0.12f));
        await client.WaitAssertion(() => Assert.That(popups.Groups[0].Offset,
            Is.GreaterThan(0).And.LessThan(popups.Groups[0].TargetOffset)));
        await client.WaitPost(() => popups.FrameUpdate(0.12f));
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.Groups[0].Offset, Is.EqualTo(popups.Groups[0].TargetOffset).Within(0.01f));
            Assert.That(popups.Groups[1].IsRowVisible(0), Is.True);
        });
        await client.WaitPost(() =>
        {
            client.EntMan.DeleteEntity(source);
            popups.FrameUpdate(0);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RowsUseStableStyleOrderAndKeepSmallAmounts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popups = client.System<ClientPopups>();
        EntityUid source = default;
        await client.WaitPost(() =>
        {
            source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            ReceivePopup(client.EntMan,
                source,
                [
                    new("SunriseFloatingPopupHealing", FixedPoint2.Epsilon),
                    new("SunriseFloatingPopupDamageSlash", -FixedPoint2.Epsilon, "Slash"),
                    new("SunriseFloatingPopupDamageBlunt", -5, "Blunt"),
                    new("SunriseFloatingPopupHealing", 0),
                ]);
        });
        await client.WaitAssertion(() =>
        {
            var rows = popups.Groups.Single().Rows;
            Assert.That(rows.Select(row => row.Text), Is.EqualTo(new[] { "-5", "-0.1", "0.1" }));
        });
        await client.WaitPost(() =>
        {
            client.EntMan.DeleteEntity(source);
            popups.FrameUpdate(0);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task QueueLimitKeepsNewestGroupIntact()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popups = client.System<ClientPopups>();
        EntityUid source = default;
        await client.WaitPost(() =>
        {
            source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            for (var i = 0; i < 3; i++)
                ReceivePopup(client.EntMan, source, TestEntries());
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.Groups, Has.Count.EqualTo(2));
            Assert.That(popups.Groups.Sum(group => group.Rows.Count), Is.EqualTo(6));
        });
        await client.WaitPost(() => ReceivePopup(client.EntMan,
            source,
            Enumerable.Repeat(new SunriseFloatingPopupEntry("SunriseFloatingPopupDamageBlunt", -1, "Blunt"), 10)
                .ToArray()));
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.Groups, Has.Count.EqualTo(1));
            Assert.That(popups.Groups[0].Rows, Has.Count.EqualTo(10));
        });
        await client.WaitPost(() =>
        {
            client.EntMan.DeleteEntity(source);
            popups.FrameUpdate(0);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GlobalQueueEvictsWholeOldestGroups()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popups = client.System<ClientPopups>();
        var sources = new List<EntityUid>();
        await client.WaitPost(() =>
        {
            for (var i = 0; i <= ClientPopups.GroupLimit; i++)
            {
                var source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                sources.Add(source);
                ReceivePopup(client.EntMan, source, TestEntries());
            }
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.Groups, Has.Count.EqualTo(ClientPopups.GroupLimit));
            Assert.That(popups.Groups[0].Source, Is.EqualTo(sources[1]));
            Assert.That(popups.Groups.All(group => group.Rows.Count == 3), Is.True);
        });
        await client.WaitPost(() =>
        {
            foreach (var source in sources)
                client.EntMan.DeleteEntity(source);
            popups.FrameUpdate(0);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DeletedSourceClearsGroup()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popups = client.System<ClientPopups>();
        EntityUid source = default;
        await client.WaitPost(() =>
        {
            source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            ReceivePopup(client.EntMan, source, TestEntries());
        });
        await client.WaitAssertion(() => Assert.That(popups.Groups, Has.Count.EqualTo(1)));
        await client.WaitPost(() =>
        {
            client.EntMan.DeleteEntity(source);
            popups.FrameUpdate(0);
        });
        await client.WaitAssertion(() => Assert.That(popups.Groups, Is.Empty));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RestartClearsGroupsAndPreservesOverlay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popups = client.System<ClientPopups>();
        EntityUid source = default;
        await client.WaitPost(() =>
        {
            source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            ReceivePopup(client.EntMan, source, TestEntries());
            ((ClientEntityManager)client.EntMan).DispatchReceivedNetworkMsg(new RoundRestartCleanupEvent());
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.Groups, Is.Empty);
            Assert.That(client.ResolveDependency<IOverlayManager>().HasOverlay<ClientOverlay>(), Is.True);
        });
        await client.WaitPost(() => client.EntMan.DeleteEntity(source));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LeavingGameplayClearsGroups()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var state = client.ResolveDependency<IStateManager>();
        var popups = client.System<ClientPopups>();
        EntityUid source = default;
        await client.WaitPost(() =>
        {
            state.RequestStateChange<GameplayState>();
            source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            ReceivePopup(client.EntMan, source, TestEntries());
        });
        await client.WaitAssertion(() => Assert.That(popups.Groups, Has.Count.EqualTo(1)));
        await client.WaitPost(() => state.RequestStateChange<MainScreen>());
        await client.WaitAssertion(() => Assert.That(popups.Groups, Is.Empty));
        await client.WaitPost(() => client.EntMan.DeleteEntity(source));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DisconnectClearsGroups()
    {
        await using var pair =
            await PoolManager.GetServerClient(new PoolSettings { Connected = true, Destructive = true });
        var client = pair.Client;
        var popups = client.System<ClientPopups>();
        await client.WaitPost(() =>
        {
            var source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            ReceivePopup(client.EntMan, source, TestEntries());
        });
        await client.WaitAssertion(() => Assert.That(popups.Groups, Has.Count.EqualTo(1)));
        await client.WaitPost(() => ((IClientNetManager)client.NetMan).ClientDisconnect("Floating popup cleanup test"));
        await pair.RunTicksSync(5);
        Assert.That(popups.Groups, Is.Empty);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DifferentMapHidesGroupAndSourcePositionFollowsMovement()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var maps = client.System<SharedMapSystem>();
        var popups = client.System<ClientPopups>();
        EntityUid map = default, otherMap = default, source = default;
        MapId mapId = default, otherId = default;
        await client.WaitPost(() =>
        {
            map = maps.CreateMap(out mapId);
            otherMap = maps.CreateMap(out otherId);
            source = client.EntMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, mapId));
            ReceivePopup(client.EntMan, source, TestEntries());
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.TryGetSourcePosition(source, mapId, out var position), Is.True);
            Assert.That(position.Position, Is.EqualTo(Vector2.Zero));
            Assert.That(popups.TryGetSourcePosition(source, otherId, out _), Is.False);
        });
        await client.WaitPost(() =>
            client.System<SharedTransformSystem>()
                .SetMapCoordinates(source, new MapCoordinates(new Vector2(3, 2), mapId)));
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.TryGetSourcePosition(source, mapId, out var position), Is.True);
            Assert.That(position.Position, Is.EqualTo(new Vector2(3, 2)));
        });
        await client.WaitPost(() =>
        {
            maps.DeleteMap(mapId);
            maps.DeleteMap(otherId);
            popups.FrameUpdate(0);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnchorUsesSpriteBoundsAndSupportsRotatedCamera()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var overlay = client.ResolveDependency<IOverlayManager>().GetOverlay<ClientOverlay>();
        var spriteSystem = client.System<SpriteSystem>();
        EntityUid source = default;
        Vector2 small = default, tall = default, rotated = default, fallback = default;
        await client.WaitPost(() =>
        {
            source = client.EntMan.SpawnEntity("Crowbar", MapCoordinates.Nullspace);
            var sprite = client.EntMan.GetComponent<SpriteComponent>(source);
            var projection = Matrix3x2.CreateScale(32, -32);
            small = overlay.GetAnchor(source, Vector2.Zero, projection, Angle.Zero);
            spriteSystem.SetScale((source, sprite), new Vector2(1, 3));
            tall = overlay.GetAnchor(source, Vector2.Zero, projection, Angle.Zero);
            var rotatedProjection = Matrix3x2.CreateRotation(MathF.PI / 2) * projection;
            rotated = overlay.GetAnchor(source, Vector2.Zero, rotatedProjection, new Angle(MathF.PI / 2));
            var noSprite = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            fallback = overlay.GetAnchor(noSprite, Vector2.Zero, projection, Angle.Zero);
            client.EntMan.DeleteEntity(noSprite);
        });
        Assert.That(tall.Y, Is.LessThan(small.Y));
        Assert.That(rotated.Y, Is.LessThan(0));
        Assert.That(fallback.Y, Is.EqualTo(-16).Within(0.01f));
        await client.WaitPost(() => client.EntMan.DeleteEntity(source));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FallbackRowUsesLocalizedDamageName()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popups = client.System<ClientPopups>();
        EntityUid source = default;
        await client.WaitPost(() =>
        {
            source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            ReceivePopup(client.EntMan, source, [new("SunriseFloatingPopupMissing", -5, "Blunt")]);
        });
        await client.WaitAssertion(() =>
        {
            ProtoId<Content.Shared.Damage.Prototypes.DamageTypePrototype> blunt = "Blunt";
            var row = popups.Groups.Single().Rows.Single();
            Assert.That(row.Label, Is.EqualTo(client.ProtoMan.Index(blunt).LocalizedName));
            Assert.That(row.Text, Does.Contain("-5"));
        });
        await client.WaitPost(() =>
        {
            client.EntMan.DeleteEntity(source);
            popups.FrameUpdate(0);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SourceLimitEvictsOldestGroupsBeforeLargerNewerGroup()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popups = client.System<ClientPopups>();
        EntityUid source = default;
        await client.WaitPost(() =>
        {
            source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            foreach (var count in new[] { 1, 6, 3 })
                ReceivePopup(client.EntMan,
                    source,
                    Enumerable.Repeat(new SunriseFloatingPopupEntry("SunriseFloatingPopupDamageBlunt", -1, "Blunt"),
                            count)
                        .ToArray());
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.Groups, Has.Count.EqualTo(1));
            Assert.That(popups.Groups[0].Rows, Has.Count.EqualTo(3));
        });
        await client.WaitPost(() =>
        {
            client.EntMan.DeleteEntity(source);
            popups.FrameUpdate(0);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WallOcclusionHidesPlateUntilWallIsRemoved()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var maps = client.System<SharedMapSystem>();
        var overlay = client.ResolveDependency<IOverlayManager>().GetOverlay<ClientOverlay>();
        EntityUid wall = default, source = default;
        MapId mapId = default;
        await client.WaitPost(() =>
        {
            maps.CreateMap(out mapId);
            source = client.EntMan.SpawnEntity(null, new MapCoordinates(new Vector2(3, 0), mapId));
            wall = client.EntMan.SpawnEntity("WallSolid", new MapCoordinates(new Vector2(1.5f, 0), mapId));
        });
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
            Assert.That(overlay.CanDrawSource(source, mapId, new MapCoordinates(Vector2.Zero, mapId), out _),
                Is.False));
        await client.WaitPost(() => client.EntMan.DeleteEntity(wall));
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
            Assert.That(overlay.CanDrawSource(source, mapId, new MapCoordinates(Vector2.Zero, mapId), out _), Is.True));
        await client.WaitPost(() => maps.DeleteMap(mapId));
        await pair.CleanReturnAsync();
    }

    private static void ReceivePopup(IEntityManager entities, EntityUid source, SunriseFloatingPopupEntry[] entries)
    {
        ((ClientEntityManager)entities).DispatchReceivedNetworkMsg(
            new SunriseFloatingPopupEvent(entities.GetNetEntity(source), entries));
    }
}
