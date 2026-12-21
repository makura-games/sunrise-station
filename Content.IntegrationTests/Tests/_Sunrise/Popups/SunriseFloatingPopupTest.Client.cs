#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.MainMenu;
using Content.Client.Popups;
using Content.Shared.Popups;
using Robust.Shared.Timing;
using Content.Client.Gameplay;
using Content.Shared.GameTicking;
using Content.Shared.FixedPoint;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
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
    public async Task DamageWindowUpdatesVisibleGroupWithoutRestarting()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popups = client.System<ClientPopups>();
        var entities = (ClientEntityManager) client.EntMan;
        EntityUid target = default;
        EntityUid other = default;

        void Show(EntityUid source, uint tick, int amount)
        {
            entities.DispatchReceivedNetworkMsg(new SunriseFloatingPopupEvent(entities.GetNetEntity(source),
                [new("SunriseFloatingPopupDamageBlunt", amount, "Blunt")], damageStartTick: tick));
        }

        await client.WaitPost(() =>
        {
            target = entities.SpawnEntity(null, MapCoordinates.Nullspace);
            other = entities.SpawnEntity(null, MapCoordinates.Nullspace);
            Show(target, 10, -4);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.Groups, Has.Count.EqualTo(1));
            Assert.That(popups.Groups[0].Alpha, Is.EqualTo(1f));
            Assert.That(popups.Groups[0].IsVisible, Is.True);
        });

        object? firstGroup = null;
        await client.WaitPost(() =>
        {
            firstGroup = popups.Groups[0];
            popups.FrameUpdate(0.1f);
            Show(other, 10, -7);
            Show(target, 10, -8);
            Show(target, 10, -8);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.Groups, Has.Count.EqualTo(2));
            Assert.That(popups.Groups[0], Is.SameAs(firstGroup));
            Assert.That(popups.Groups[0].Age, Is.EqualTo(0.1f));
            Assert.That(popups.Groups[0].Rows.Single().Text, Is.EqualTo("-8"));
            Assert.That(popups.Groups[1].Rows.Single().Text, Is.EqualTo("-7"));
        });

        await client.WaitPost(() =>
        {
            popups.FrameUpdate(0.4f);
            Show(target, 50, -3);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.Groups, Has.Count.EqualTo(3));
            Assert.That(popups.Groups[2].IsVisible, Is.True);
            Assert.That(popups.Groups[2].Alpha, Is.EqualTo(1f));
        });

        await client.WaitPost(() =>
        {
            entities.DeleteEntity(target);
            entities.DeleteEntity(other);
            popups.FrameUpdate(0);
        });
        await pair.CleanReturnAsync();
    }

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
            Assert.That(popups.Groups[0].Rows[1].Text, Is.EqualTo("-3"));
            Assert.That(popups.Groups[0].Rows[2].Text, Is.EqualTo("3"));
        });
        await client.WaitPost(() => popups.FrameUpdate(0.95f));
        await client.WaitAssertion(() => Assert.That(popups.Groups[0].Rows, Has.Count.EqualTo(3)));
        await client.WaitPost(() => popups.FrameUpdate(0.96f));
        await client.WaitAssertion(() => Assert.That(popups.Groups, Is.Empty));
        await client.WaitPost(() => client.EntMan.DeleteEntity(source));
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
            Assert.That(popups.Groups[0].Layout.Lines.Select(line => line.Count), Is.EqualTo(new[] { 3, 3, 3, 1 }));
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
        await client.WaitAssertion(() => Assert.That(popups.Groups, Is.Empty));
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

    [Test]
    public async Task TextPredictionAndRepeatsUseOriginalLabels()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var popups = client.System<PopupSystem>();
        var entities = (ClientEntityManager) client.EntMan;
        const string message = "Доступ запрещён!";
        EntityUid source = default;
        EntityCoordinates coordinates = default;

        await client.WaitPost(() =>
        {
            source = entities.SpawnEntity(null, MapCoordinates.Nullspace);
            var tick = client.ResolveDependency<IGameTiming>().CurTick;
            popups.PopupEntity(message, source, PopupType.MediumCaution);
            entities.DispatchReceivedNetworkMsg(new PopupEntityEvent(message, PopupType.MediumCaution,
                tick, entities.GetNetEntity(source)));
        });
        object? labelObj = null;
        await client.WaitAssertion(() =>
        {
            var label = popups.WorldLabels.Single();
            Assert.That(label.Repeats, Is.EqualTo(1));
        });

        await client.WaitPost(() =>
        {
            labelObj = popups.WorldLabels.Single();
            popups.PopupEntity(message, source, PopupType.MediumCaution);
            popups.PopupEntity(message, source, PopupType.MediumCaution);
        });
        await client.WaitAssertion(() =>
        {
            var label = popups.WorldLabels.Single();
            Assert.That(label, Is.SameAs(labelObj));
            Assert.That(label.Repeats, Is.EqualTo(3));
            Assert.That(label.Text, Does.Contain("3"));
        });

        await client.WaitPost(() =>
        {
            var tick = client.ResolveDependency<IGameTiming>().CurTick;
            coordinates = new EntityCoordinates(source, Vector2.One);
            popups.PopupCoordinates("Coordinate", coordinates, predictionKey: 123);
            entities.DispatchReceivedNetworkMsg(new PopupCoordinatesEvent("Coordinate", PopupType.Small,
                tick, entities.GetNetCoordinates(coordinates), 123));
            popups.PopupCursor("Cursor");
            entities.DispatchReceivedNetworkMsg(new PopupCursorEvent("Cursor", PopupType.Small, tick));
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.WorldLabels, Has.Count.EqualTo(2));
            Assert.That(popups.CursorLabels, Has.Count.EqualTo(1));
            var label = popups.WorldLabels.Single(x => x == labelObj);
            Assert.That(label.Source, Is.EqualTo(source));
            var coordinateLabel = popups.WorldLabels.Single(x => x != label);
            Assert.That(coordinateLabel.Source, Is.Null);
            Assert.That(coordinateLabel.InitialPos, Is.EqualTo(coordinates));
            Assert.That(coordinateLabel.Repeats, Is.EqualTo(1));
            Assert.That(popups.CursorLabels.Single().Repeats, Is.EqualTo(1));
        });

        await client.WaitPost(() => popups.FrameUpdate(PopupSystem.MinimumPopupLifetime + 0.01f));
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.WorldLabels.Single(), Is.SameAs(labelObj));
            Assert.That(popups.CursorLabels, Is.Empty);
        });

        await client.WaitPost(() =>
        {
            popups.FrameUpdate(PopupSystem.MaximumPopupLifetime + 1);
            entities.DeleteEntity(source);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(popups.WorldLabels, Is.Empty);
            Assert.That(popups.CursorLabels, Is.Empty);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PopupModesToggleIndependentlyAndLegacyThemeMapsToPixel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var cfg = client.ResolveDependency<Robust.Shared.Configuration.IConfigurationManager>();
        var popups = client.System<ClientPopups>();
        var vanilla = client.System<PopupSystem>();
        var oldText = cfg.GetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.EnhancedPopups);
        var oldDamage = cfg.GetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.EnhancedDamagePopups);
        var oldEmotes = cfg.GetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.EnhancedEmotePopups);
        var oldTheme = cfg.GetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.PopupTheme);
        EntityUid source = default;
        try
        {
            await client.WaitPost(() =>
            {
                source = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
                cfg.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.PopupTheme, "doafter");
                cfg.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.EnhancedPopups, false);
                cfg.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.EnhancedDamagePopups, true);
                cfg.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.EnhancedEmotePopups, true);
                ReceivePopup(client.EntMan, source, TestEntries());
            });
            await client.WaitAssertion(() =>
            {
                Assert.That(popups.Settings.Theme, Is.EqualTo(Content.Client._Sunrise.Popups.SunrisePopupTheme.Pixel));
                Assert.That(vanilla.Presenter, Is.Null);
                Assert.That(popups.Groups, Has.Count.EqualTo(1));
                Assert.That(popups.TryAddAction(source, "Тестовое действие", 3), Is.True);
            });

            await client.WaitPost(() =>
            {
                cfg.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.EnhancedPopups, true);
                cfg.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.EnhancedDamagePopups, false);
                cfg.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.EnhancedEmotePopups, false);
            });
            await client.WaitAssertion(() =>
            {
                Assert.That(vanilla.Presenter, Is.Not.Null);
                Assert.That(popups.Groups, Is.Empty);
                Assert.That(popups.Actions, Is.Empty);
                Assert.That(popups.TryAddAction(source, "Не должно перехватиться", 3), Is.False);
            });
        }
        finally
        {
            await client.WaitPost(() =>
            {
                cfg.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.EnhancedPopups, oldText);
                cfg.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.EnhancedDamagePopups, oldDamage);
                cfg.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.EnhancedEmotePopups, oldEmotes);
                cfg.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.PopupTheme, oldTheme);
                client.EntMan.DeleteEntity(source);
            });
        }

        await pair.CleanReturnAsync();
    }

    private static void ReceivePopup(IEntityManager entities, EntityUid source, SunriseFloatingPopupEntry[] entries)
    {
        ((ClientEntityManager)entities).DispatchReceivedNetworkMsg(
            new SunriseFloatingPopupEvent(entities.GetNetEntity(source), entries));
    }
}
