using Content.Client.Items;
using Content.Shared.Charges.Components;
using Content.Shared.Charges.Systems;
using Content.Shared.Flash;
using Content.Shared.Interaction;
using Content.Shared.StatusEffectNew;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Holiday;
using Content.Shared._Sunrise.CopyMachine;
using Content.Shared.Paper;
using Content.Server.MassMedia.Components;
using Content.Server.MassMedia.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Station.Components;
using Content.Server._Sunrise.Messenger;
using Content.Shared._Sunrise.DeviceNetwork;
using Content.Shared._Sunrise.Messenger;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.DeviceNetwork.Events;
using System;
using System.IO;
using Content.Client._Sunrise.Photography;
using Content.Client.IconSmoothing;
using Content.Shared.GameTicking;
using Robust.Shared.Network;
using System.Linq;
using Content.Shared._Sunrise.CartridgeLoader.Cartridges;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CartridgeLoader;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Serialization;
using System.Numerics;
using Content.Server._Sunrise.Photography;
using Content.Shared._Sunrise.Photography;
using Content.Shared._Sunrise.Footprints;
using Content.Shared.Stealth.Components;
using Content.Shared.MassMedia.Components;
using Content.Shared.MassMedia.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Photography;

[TestFixture]
public sealed class PhotoSnapshotTests
{
    [Test]
    public async Task OnlyCurrentHolderCanDownloadEvenWithCachedCopy()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, Fresh = true });
        await using var otherPair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Fresh = true });
        var server = pair.Server;
        var other = otherPair.Client;
        var em = server.EntMan;
        await other.Connect(server);
        await Sync(30);
        var map = await pair.CreateTestMap();
        EntityUid a = default, b = default, print = default;
        PhotoLink link = default;
        await server.WaitAssertion(() =>
        {
            a = em.SpawnEntity("MobHuman", map.GridCoords);
            b = em.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, a);
            server.PlayerMan.SetAttachedEntity(server.PlayerMan.Sessions.Single(x => x != pair.Player), b);
            print = em.SpawnEntity("SunrisePhotograph", map.GridCoords);
            Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(a, print), Is.True);
            Assert.That(em.System<PhotoStoreSystem>().TryStore(print, PhotoSource.Print,
                new PhotoSnapshot(1, [new PhotoTile("FloorSteel", Vector2.Zero, 0)], []), out link), Is.True);
        });
        await Sync(20);
        await CheckAccess(true);
        await CheckAccess(true);
        await server.WaitAssertion(() =>
        {
            var hands = em.System<SharedHandsSystem>();
            Assert.That(hands.TryDrop(a, print), Is.True);
            Assert.That(hands.TryPickupAnyHand(b, print), Is.True);
        });
        await CheckAccess(false);
        await other.WaitPost(() => ((IClientNetManager)other.NetMan).ClientDisconnect("Photo test complete"));
        await Sync(10);
        await server.WaitAssertion(() =>
        {
            var queue = em.System<PhotoDeliverySystem>();
            Assert.That(queue.TryQueue(pair.Player!, link, false), Is.True);
            em.EventBus.RaiseEvent(EventSource.Local, new RoundRestartCleanupEvent());
            Assert.That(queue.Pending, Is.Zero);
            Assert.That(em.System<PhotoStoreSystem>().StoredBytes, Is.Zero);
            Assert.That(em.System<PhotoStoreSystem>().CanRead(b, link), Is.False);
        });
        await otherPair.CleanReturnAsync();
        await pair.CleanReturnAsync();

        async Task Sync(int ticks) => await Task.WhenAll(pair.RunTicksSync(ticks), other.WaitRunTicks(ticks));

        async Task CheckAccess(bool first)
        {
            bool? receivedA = null;
            await pair.Client.WaitPost(() => pair.Client.System<PhotoPreviewSystem>().Request(link, s => receivedA = s != null));
            await server.WaitAssertion(() =>
            {
                var second = server.PlayerMan.Sessions.Single(x => x != pair.Player);
                Assert.That(second.AttachedEntity, Is.EqualTo(b));
                var store = em.System<PhotoStoreSystem>();
                Assert.That(store.Read(second.AttachedEntity!.Value, link) != null, Is.EqualTo(!first));
                Assert.That(em.System<PhotoDeliverySystem>().TryQueue(second, link, false), Is.True);
            });
            for (var i = 0; i < 10 && receivedA == null; i++)
                await Sync(5);
            Assert.That(receivedA, Is.EqualTo(first));
        }
    }

    [Test]
    public async Task StoreTracksOwnershipCopiesAndLimits()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var cfg = server.Resolve<IConfigurationManager>();
            var store = em.System<PhotoStoreSystem>();
            var a = em.SpawnEntity("MobHuman", map.GridCoords);
            var b = em.SpawnEntity("MobHuman", map.GridCoords);
            var print = em.SpawnEntity("SunrisePhotograph", map.GridCoords);
            var copy = em.SpawnEntity("SunrisePhotograph", map.GridCoords);
            var hands = em.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(a, print), Is.True);
            var scene = new PhotoSnapshot(1, [new PhotoTile("FloorSteel", Vector2.Zero, 0)], []);
            Assert.That(store.TryStore(print, PhotoSource.Print, scene, out var link), Is.True);
            var bytes = store.StoredBytes;
            Assert.That(bytes, Is.Positive);
            Assert.That(store.CanRead(a, link), Is.True);
            Assert.That(store.CanRead(b, link), Is.False);
            Assert.That(hands.TryDrop(a, print), Is.True);
            Assert.That(hands.TryPickupAnyHand(b, print), Is.True);
            Assert.That(store.CanRead(a, link), Is.False);
            Assert.That(store.CanRead(b, link), Is.True);
            Assert.That(store.TryLink(link, copy, PhotoSource.Print, out var second), Is.True);
            Assert.That(second.Id, Is.EqualTo(link.Id));
            Assert.That(store.StoredBytes, Is.EqualTo(bytes));
            var publisher = em.SpawnEntity(null, map.GridCoords);
            var news = em.EnsureComponent<StationNewsComponent>(publisher);
            Assert.That(store.CanForward(b, link), Is.True);
            Assert.That(store.CanForward(a, link), Is.False);
            Assert.That(store.TryLink(link, publisher, PhotoSource.Article, out var article), Is.True);
            Assert.That(store.CanRead(a, article), Is.False);
            news.Articles.Add(new NewsArticle { Photos = [article] });
            Assert.That(store.CanRead(a, article), Is.True);
            news.Articles.Clear();
            Assert.That(store.CanRead(a, article), Is.False);
            store.Release(article);
            cfg.SetCVar(SunriseCCVars.PhotoRoundBytes, (int) bytes);
            Assert.That(store.TryStore(publisher, PhotoSource.Article, scene, out _), Is.False);
            em.DeleteEntity(print);
            Assert.That(store.StoredBytes, Is.EqualTo(bytes));
            Assert.That(hands.TryPickupAnyHand(a, copy), Is.True);
            Assert.That(store.CanRead(a, second), Is.True);
            Assert.That(store.CanRead(b, link), Is.False);
            store.Release(second);
            store.Release(second);
            Assert.That(store.StoredBytes, Is.Zero);
            cfg.SetCVar(SunriseCCVars.PhotoFrameBytes, 1);
            Assert.That(store.TryStore(copy, PhotoSource.Print, scene, out _), Is.False);
            Assert.That(store.StoredBytes, Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task InstantCameraPrintsOnceAndOnlyReloadsWhenEmpty()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        var userId = pair.Client.User!.Value;
        await server.WaitAssertion(() =>
        {
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = false;
            var user = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.5f)));
            server.PlayerMan.SetAttachedEntity(server.PlayerMan.GetSessionById(userId), user);
            var camera = em.SpawnEntity("SunriseInstantCamera", map.GridCoords);
            var film = em.SpawnEntity("SunriseCameraFilm", map.GridCoords);
            var hands = em.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(user, camera), Is.True);
            var ui = em.System<UserInterfaceSystem>();
            ui.OpenUi(camera, SunriseInstantCameraUiKey.Key, user);
            var capture = em.System<PhotoCaptureSystem>();
            var body = em.GetComponent<SunriseInstantCameraComponent>(camera);
            Assert.That(body.Remaining, Is.EqualTo(10));
            var aim = new PhotoAim(1, 0);
            Assert.That(capture.TryTakePhoto(camera, user, aim, true), Is.True);
            Assert.That(capture.TryTakePhoto(camera, user, aim, true), Is.False);
            Assert.That(body.Remaining, Is.EqualTo(9));
            var print = hands.EnumerateHeld(user).Single(uid => em.HasComponent<SunrisePhotographComponent>(uid));
            Assert.That(em.System<PhotoStoreSystem>().Count(print), Is.EqualTo(1));
            ui.TryGetUiState<PaperComponent.PaperBoundUserInterfaceState>(print, PaperComponent.PaperUiKey.Key, out var state);
            Assert.That(state?.Photo, Is.Not.Null);
            if (state?.Photo is { } link)
                Assert.That(em.System<PhotoStoreSystem>().CanRead(user, link), Is.True);

            Assert.That(hands.TryDrop(user, print), Is.True);
            Assert.That(hands.TryPickupAnyHand(user, film), Is.True);
            Assert.That(capture.TryLoadFilm(camera, user, film), Is.False);
            body.Remaining = 0;
            body.ReadyAt = TimeSpan.Zero;
            Assert.That(capture.TryTakePhoto(camera, user, aim, false), Is.False);
            Assert.That(capture.TryLoadFilm(camera, user, film), Is.True);
            Assert.That(body.Remaining, Is.EqualTo(10));
            Assert.That(hands.IsHolding(user, film, out _), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task InstantCameraOpensUiAndReadsFloorPrint()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        var userId = pair.Client.User!.Value;
        await server.WaitAssertion(() =>
        {
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = false;
            var user = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.5f)));
            server.PlayerMan.SetAttachedEntity(server.PlayerMan.GetSessionById(userId), user);

            var hands = em.System<SharedHandsSystem>();
            var inv = em.System<InventorySystem>();
            var interaction = em.System<SharedInteractionSystem>();
            var ui = em.System<UserInterfaceSystem>();
            var capture = em.System<PhotoCaptureSystem>();
            var store = em.System<PhotoStoreSystem>();

            // Камера при активации в руке должна открывать интерфейс, а не надеваться в слот шеи.
            var camera = em.SpawnEntity("SunriseInstantCamera", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, camera), Is.True);
            Assert.That(interaction.UseInHandInteraction(user, camera), Is.True);
            Assert.That(inv.TryGetSlotEntity(user, "neck", out _), Is.False);
            Assert.That(ui.IsUiOpen(camera, SunriseInstantCameraUiKey.Key, user), Is.True);

            var aim = new PhotoAim(1, 0);
            Assert.That(capture.TryTakePhoto(camera, user, aim, false), Is.True);
            var print = hands.EnumerateHeld(user).Single(uid => em.HasComponent<SunrisePhotographComponent>(uid));
            ui.TryGetUiState<PaperComponent.PaperBoundUserInterfaceState>(print, PaperComponent.PaperUiKey.Key, out var state);
            var link = state!.Photo!.Value;

            // Снимок на полу можно осмотреть через E (ActivateInWorld), пока окно открыто.
            Assert.That(hands.TryDrop(user, print), Is.True);
            Assert.That(store.CanRead(user, link), Is.False);
            Assert.That(interaction.InteractionActivate(user, print), Is.True);
            Assert.That(ui.IsUiOpen(print, PaperComponent.PaperUiKey.Key, user), Is.True);
            Assert.That(store.CanRead(user, link), Is.True);
            Assert.That(store.CanForward(user, link), Is.False);
            ui.CloseUi(print, PaperComponent.PaperUiKey.Key, user);
            Assert.That(store.CanRead(user, link), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TravelCameraOpensUiTakesPhotosAndFlashes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        var userId = pair.Client.User!.Value;
        NetEntity netTravelCamera = default;
        await server.WaitAssertion(() =>
        {
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = false;
            var user = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.5f)));
            var target = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            server.PlayerMan.SetAttachedEntity(server.PlayerMan.GetSessionById(userId), user);

            var hands = em.System<SharedHandsSystem>();
            var inv = em.System<InventorySystem>();
            var interaction = em.System<SharedInteractionSystem>();
            var ui = em.System<UserInterfaceSystem>();
            var capture = em.System<PhotoCaptureSystem>();
            var charges = em.System<SharedChargesSystem>();
            var status = em.System<StatusEffectsSystem>();

            // Версия камеры для аплинка открывает интерфейс в руке, снимает фото и слепит при клике по миру.
            var travelCamera = em.SpawnEntity("SunriseTravelCamera", map.GridCoords);
            netTravelCamera = em.GetNetEntity(travelCamera);
            Assert.That(hands.TryPickupAnyHand(user, travelCamera), Is.True);
            Assert.That(interaction.UseInHandInteraction(user, travelCamera), Is.True);
            Assert.That(inv.TryGetSlotEntity(user, "neck", out _), Is.False);
            Assert.That(ui.IsUiOpen(travelCamera, SunriseInstantCameraUiKey.Key, user), Is.True);
            Assert.That(status.HasStatusEffect(target, SharedFlashSystem.FlashedKey), Is.False);

            var aim = new PhotoAim(1, 0);
            Assert.That(capture.TryTakePhoto(travelCamera, user, aim, false), Is.True);
            Assert.That(em.GetComponent<SunriseInstantCameraComponent>(travelCamera).Remaining, Is.EqualTo(9));
            Assert.That(charges.GetCurrentCharges(travelCamera), Is.EqualTo(4));

            interaction.InteractUsingRanged(user, travelCamera, target, map.GridCoords.Offset(new Vector2(1.5f, 0.5f)), true);
            Assert.That(charges.GetCurrentCharges(travelCamera), Is.EqualTo(3));
            Assert.That(status.HasStatusEffect(target, SharedFlashSystem.FlashedKey), Is.True);
        });
        await pair.RunTicksSync(5);
        await pair.Client.WaitAssertion(() =>
        {
            var clientEm = pair.Client.EntMan;
            var clientCamera = clientEm.GetEntity(netTravelCamera);
            Assert.That(clientEm.GetComponent<SunriseInstantCameraComponent>(clientCamera).Remaining, Is.EqualTo(9));
            var statusMsg = new ItemStatusCollectMessage();
            clientEm.EventBus.RaiseLocalEvent(clientCamera, statusMsg, true);
            Assert.That(statusMsg.Controls, Has.Count.EqualTo(2));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PdaFrameFollowsCardinalDirectionWithoutSnappingToTiles()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var transform = em.System<SharedTransformSystem>();
            var framing = em.System<PhotoFraming>();
            var user = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.23f, 0.62f)));
            var gridAngle = Angle.FromDegrees(31);
            transform.SetLocalRotation(map.Grid.Owner, gridAngle);
            foreach (var degrees in new[] { 0, 90, 180, 270 })
            {
                transform.SetLocalRotation(user, Angle.FromDegrees(degrees + 32));
                var direction = (gridAngle + Angle.FromDegrees(degrees)).RotateVec(-Vector2.UnitY);
                var expected = transform.GetWorldPosition(user) + direction * 2;
                Assert.That(Vector2.Distance(framing.GetCameraPosition(user), expected), Is.LessThan(0.001f));
            }

            var origin = transform.GetWorldPosition(user);
            var wall = em.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.23f, -0.38f)));
            em.EnsureComponent<OccluderComponent>(wall);
            em.System<OccluderSystem>().UpdateTreePositions();
            transform.SetLocalRotation(user, Angle.Zero);
            Assert.That(Vector2.Distance(framing.GetCameraPosition(user), origin), Is.LessThan(1f));
            transform.SetLocalRotation(user, Angle.FromDegrees(90));
            Assert.That(Vector2.Distance(framing.GetCameraPosition(user, 9f), origin), Is.EqualTo(9f).Within(0.001f));
            Assert.That(new PhotoAim(float.NaN, 0).Valid, Is.False);
            Assert.That(new PhotoAim(10f, 0).Valid, Is.False);
            Assert.That(new PhotoAim(2f, double.PositiveInfinity).Valid, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CaptureRequiresAuthorizedDeviceAndOpenProgram()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        var userId = pair.Client.User!.Value;
        await server.WaitAssertion(() =>
        {
            var cfg = server.Resolve<IConfigurationManager>();
            var session = server.PlayerMan.GetSessionById(userId);
            var user = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.5f)));
            server.PlayerMan.SetAttachedEntity(session, user);
            var capture = em.System<PhotoCaptureSystem>();
            var camera = em.SpawnEntity("SunriseInstantCamera", map.GridCoords);
            var hands = em.System<SharedHandsSystem>();
            var aimWithoutUi = new PhotoAim(1, 0);
            Assert.That(capture.TryTakePhoto(camera, user, aimWithoutUi, false), Is.False);
            Assert.That(hands.TryPickupAnyHand(user, camera), Is.True);
            Assert.That(capture.TryTakePhoto(camera, user, aimWithoutUi, false), Is.False);
            Assert.That(em.GetComponent<SunriseInstantCameraComponent>(camera).Remaining, Is.EqualTo(10));

            var pda = em.SpawnEntity("PassengerPDA", map.GridCoords);
            Assert.That(em.System<InventorySystem>().TryEquip(user, pda, "belt"), Is.True);
            var loader = em.GetComponent<CartridgeLoaderComponent>(pda);
            var programs = em.System<CartridgeLoaderSystem>();
            if (!programs.HasProgram<PhotoCartridgeComponent>((pda, loader)))
                programs.InstallProgram((pda, loader), "PhotoCartridge");
            var program = programs.TryGetProgram<PhotoCartridgeComponent>((pda, loader))!.Value;
            programs.ActivateProgram((pda, loader), program.Owner);
            Assert.That(capture.TryCapture(pda, user, program.Owner), Is.False);
            em.System<UserInterfaceSystem>().OpenUi(pda, loader.UiKey, user);
            Assert.That(capture.CanCapture(pda, user, program.Owner), Is.True);
            cfg.SetCVar(SunriseCCVars.PhotoGallerySize, 0);
            Assert.That(capture.TryCapture(pda, user, program.Owner), Is.False);
            cfg.SetCVar(SunriseCCVars.PhotoGallerySize, 50);
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = false;
            em.System<SharedTransformSystem>().SetLocalRotation(user, Angle.FromDegrees(23));
            var aim = new PhotoAim(9f, 0);
            em.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(0, -9), map.Tile.Tile);
            em.SpawnEntity("Pen", map.GridCoords.Offset(new Vector2(0.5f, -8.5f)));
            Assert.That(capture.TryCapture(pda, user, program.Owner, aim: aim), Is.True);
            Assert.That(capture.TryCapture(pda, user, program.Owner), Is.False);
            var store = em.System<PhotoStoreSystem>();
            var entry = store.Gallery(program.Owner).Single();
            var scene = store.Read(user, entry.Link)!.Value.Scene;
            Assert.That(scene.Grids.Single().Rotation, Is.EqualTo(0f).Within(0.001f));
            Assert.That(scene.Layers.Any(l => l.Prototype == "Pen"), Is.True);
            Assert.That(store.CanRead(user, entry.Link), Is.True);
            var delivery = em.System<PhotoDeliverySystem>();
            Assert.That(delivery.TryQueue(session, entry.Link, false), Is.True);
            Assert.That(delivery.TryQueue(session, entry.Link, true), Is.True);
            Assert.That(delivery.Pending, Is.EqualTo(1));
            Assert.That(delivery.TryQueue(session, entry.Link with { Reference = Guid.NewGuid() }, false), Is.True);
            var budget = cfg.GetCVar(SunriseCCVars.PhotoSessionBytes);
            cfg.SetCVar(SunriseCCVars.PhotoSessionBytes, 1);
            delivery.Update(0f);
            Assert.That(delivery.Pending, Is.EqualTo(2));
            cfg.SetCVar(SunriseCCVars.PhotoSessionBytes, budget);
            cfg.SetCVar(SunriseCCVars.PhotoQueueSize, 1);
            Assert.That(delivery.TryQueue(session, default, false), Is.False);
            Assert.That(store.CanRead(user, entry.Link with { Reference = Guid.NewGuid() }), Is.False);
            em.System<UserInterfaceSystem>().CloseUi(pda, loader.UiKey, user);
            var station = em.SpawnEntity(null, map.GridCoords);
            var news = em.EnsureComponent<StationNewsComponent>(station);
            Assert.That(store.CanRead(user, entry.Link), Is.False);
            if (!programs.HasProgram<Content.Server._Sunrise.CartridgeLoader.Cartridges.MessengerCartridgeComponent>((pda, loader)))
                programs.InstallProgram((pda, loader), "MessengerCartridge");
            var chat = programs.TryGetProgram<Content.Server._Sunrise.CartridgeLoader.Cartridges.MessengerCartridgeComponent>((pda, loader))!.Value;
            programs.ActivateProgram((pda, loader), chat.Owner);
            em.System<UserInterfaceSystem>().OpenUi(pda, loader.UiKey, user);
            Assert.That(store.CanRead(user, entry.Link), Is.True);
            em.System<UserInterfaceSystem>().CloseUi(pda, loader.UiKey, user);
            Assert.That(store.AttachmentGallery(user, pda).Single().Link, Is.EqualTo(entry.Link));
            Assert.That(store.AttachmentGallery(user).Single().Link, Is.EqualTo(entry.Link));
            Assert.That(store.CanAttach(user, entry.Link, camera), Is.False);
            Assert.That(store.TryPublish(user, station, [entry.Link, entry.Link], out _), Is.False);
            Assert.That(store.TryPublish(user, station, [entry.Link, default], out _), Is.False);
            Assert.That(store.Count(station), Is.Zero);
            em.AddComponent<StationDataComponent>(station);
            em.System<StationSystem>().AddGridToStation(station, map.Grid);
            var console = em.SpawnEntity(null, map.GridCoords);
            var writer = em.EnsureComponent<NewsWriterComponent>(console);
            var draft = new NewsWriterSaveDraftMessage("Title", "Content", [default, entry.Link])
                { Actor = user, UiKey = NewsWriterUiKey.Key };
            em.EventBus.RaiseLocalEvent(console, draft);
            var photos = writer.DraftPhotos;
            Assert.That(photos, Is.EqualTo(new[] { entry.Link }));
            Assert.That(store.Count(station), Is.Zero);
            var publisher = em.System<NewsSystem>();
            Assert.That(publisher.TryAddNews(console, "Title", "Content", out _, actor: user, photos: photos), Is.True);
            var published = news.Articles.Single().Photos!.Single();
            Assert.That(published.Id, Is.EqualTo(entry.Link.Id));
            Assert.That(published.Reference, Is.Not.EqualTo(entry.Link.Reference));
            var messenger = em.SpawnEntity(null, map.GridCoords);
            em.EnsureComponent<Content.Server._Sunrise.Messenger.MessengerServerComponent>(messenger);
            Assert.That(store.TryForward(user, entry.Link, messenger, PhotoSource.Message, out var sent), Is.True);
            Assert.That(store.CanRead(user, sent), Is.False);
            var foreign = em.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(store.CanForward(foreign, entry.Link), Is.False);
            Assert.That(store.TryForward(foreign, entry.Link, station, PhotoSource.Article, out _), Is.False);
            store.Release(entry.Link);
            Assert.That(store.CanRead(user, published), Is.True);
            var delete = new NewsWriterDeleteMessage(0) { Actor = user, UiKey = NewsWriterUiKey.Key };
            em.EventBus.RaiseLocalEvent(console, delete);
            Assert.That(news.Articles, Is.Empty);
            Assert.That(store.Count(station), Is.Zero);
            store.Release(sent);
            Assert.That(store.StoredBytes, Is.Zero);
            Assert.That(store.CanRead(user, entry.Link), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PrinterKeepsReadOnlyPhotoAfterGalleryDeletion()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        var user = EntityUid.Invalid;
        var printer = EntityUid.Invalid;
        var original = default(PhotoLink);
        await server.WaitAssertion(() =>
        {
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(server.PlayerMan.GetSessionById(pair.Client.User!.Value), user);
            var hands = em.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(user, em.SpawnEntity("Pen", map.GridCoords)), Is.True);
            var pda = em.SpawnEntity("PassengerPDA", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, pda), Is.True);
            var loader = em.GetComponent<CartridgeLoaderComponent>(pda);
            var programs = em.System<CartridgeLoaderSystem>();
            if (!programs.HasProgram<PhotoCartridgeComponent>((pda, loader)))
                programs.InstallProgram((pda, loader), "PhotoCartridge");
            var program = programs.TryGetProgram<PhotoCartridgeComponent>((pda, loader))!.Value;
            var store = em.System<PhotoStoreSystem>();
            var scene = new PhotoSnapshot(1, [new PhotoTile("FloorSteel", Vector2.Zero, 0)], []);
            Assert.That(store.TryStore(program.Owner, PhotoSource.Gallery, scene, out original), Is.True);
            printer = em.SpawnEntity("CopyMachineFilled", map.GridCoords);
            var machine = em.GetComponent<CopyMachineComponent>(printer);
            machine.JobDuration = 0;
            var ui = em.System<UserInterfaceSystem>();
            ui.OpenUi(printer, CopyMachineUiKey.Key, user);
            Assert.That(store.CanRead(user, original), Is.True);
            void Print(PhotoLink link) => em.EventBus.RaiseLocalEvent(printer,
                new CopyMachinePrintPhotoMessage(link) { Actor = user, UiKey = CopyMachineUiKey.Key });
            Print(original with { Reference = Guid.NewGuid() });
            Assert.That(machine.JobQueue, Is.Empty);
            Print(original);
            Assert.That(store.Count(printer), Is.EqualTo(1));
            em.EventBus.RaiseLocalEvent(printer,
                new CopyMachineCancelJobMessage(0) { Actor = user, UiKey = CopyMachineUiKey.Key });
            Assert.That(store.Count(printer), Is.Zero);
            Print(original);
            Assert.That(machine.JobQueue.Count, Is.EqualTo(1));
            ui.CloseUi(printer, CopyMachineUiKey.Key, user);
            store.Release(original);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var store = em.System<PhotoStoreSystem>();
            Assert.That(store.Count(printer), Is.Zero);
            var query = em.EntityQueryEnumerator<PaperComponent>();
            var sheetId = EntityUid.Invalid;
            while (query.MoveNext(out var uid, out var paper))
            {
                if (paper.PhotoHeader?.Id == original.Id)
                {
                    Assert.That(sheetId, Is.EqualTo(EntityUid.Invalid));
                    sheetId = uid;
                }
            }

            Assert.That(sheetId, Is.Not.EqualTo(EntityUid.Invalid));
            var sheet = em.GetComponent<PaperComponent>(sheetId);
            var link = sheet.PhotoHeader!.Value;
            Assert.That(sheet.EditingDisabled, Is.True);
            var ui = em.System<UserInterfaceSystem>();
            ui.OpenUi(sheetId, PaperComponent.PaperUiKey.Key, user);
            Assert.That(store.CanRead(user, link), Is.True);
            em.EventBus.RaiseLocalEvent(sheetId, new PaperComponent.PaperInputTextMessage("test")
                { Actor = user, UiKey = PaperComponent.PaperUiKey.Key });
            Assert.That(sheet.Content, Is.Empty);
            Assert.That(ui.TryGetUiState<PaperComponent.PaperBoundUserInterfaceState>(sheetId,
                PaperComponent.PaperUiKey.Key, out var state), Is.True);
            Assert.That(state!.Photo, Is.EqualTo(link));
            em.DeleteEntity(sheetId);
            Assert.That(store.StoredBytes, Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task MessengerKeepsPhotoUntilMessageDeletion(bool groupChat)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            var pda = em.SpawnEntity("PassengerPDA", map.GridCoords);
            Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(user, pda), Is.True);
            var loader = em.GetComponent<CartridgeLoaderComponent>(pda);
            var programs = em.System<CartridgeLoaderSystem>();
            if (!programs.HasProgram<PhotoCartridgeComponent>((pda, loader)))
                programs.InstallProgram((pda, loader), "PhotoCartridge");
            var program = programs.TryGetProgram<PhotoCartridgeComponent>((pda, loader))!.Value;
            var store = em.System<PhotoStoreSystem>();
            var scene = new PhotoSnapshot(1, [new PhotoTile("FloorSteel", Vector2.Zero, 0)], []);
            Assert.That(store.TryStore(program.Owner, PhotoSource.Gallery, scene, out var original), Is.True);
            var uid = em.SpawnEntity(null, map.GridCoords);
            var state = em.EnsureComponent<MessengerServerComponent>(uid);
            var system = em.System<MessengerServerSystem>();
            var device = em.GetComponent<DeviceNetworkComponent>(pda);
            var sender = device.Address!;
            var users = state.Users;
            var groups = state.Groups;
            users[sender] = new MessengerUser(sender, "Alice");
            users["bob"] = new MessengerUser("bob", "Bob");
            groups["team"] = new MessengerGroup("team", "Team", ["bob"]);
            var data = new SunriseNetworkPayload
            {
                ["content"] = string.Empty,
                ["photo"] = original,
                ["recipient_id"] = groupChat ? string.Empty : "bob",
                ["group_id"] = groupChat ? "team" : string.Empty,
            };
            var packet = new DeviceNetworkPacketEvent<SunriseNetworkPayload>(0, null, 0, sender, (pda, device),
                new SunriseNetworkPayload { [MessengerCommands.CmdSendMessage] = data });
            if (groupChat)
            {
                system.HandleSendMessage(uid, state, packet);
                Assert.That(store.Count(uid), Is.Zero);
                groups["team"].Members.Add(sender);
            }

            system.HandleSendMessage(uid, state, packet);
            var (chat, history) = state.MessageHistory.Single();
            var message = history.Single();
            Assert.That(message.Photo!.Value.Id, Is.EqualTo(original.Id));
            Assert.That(message.Photo.Value.Reference, Is.Not.EqualTo(original.Reference));
            store.Release(original);
            Assert.That(store.Count(uid), Is.EqualTo(1));
            packet.Data[MessengerCommands.CmdDeleteMessage] = new SunriseNetworkPayload
            {
                ["chat_id"] = chat,
                ["message_id"] = message.MessageId,
            };
            system.HandleDeleteMessage(uid, state, packet);
            Assert.That(history, Is.Empty);
            Assert.That(store.StoredBytes, Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PhotoSceneCommandCapturesAndReplaysWorld()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        EntityUid user = default;
        PhotoLink link = default;

        void Execute(params string[] args)
        {
            var host = server.Resolve<Robust.Shared.Console.IConsoleHost>();
            host.AvailableCommands["photoscene"].Execute(host.GetSessionShell(pair.Player!), "photoscene", args);
        }

        await server.WaitAssertion(() =>
        {
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = true;
            var maps = em.System<SharedMapSystem>();
            maps.SetAmbientLight(map.MapId, new Color(0.25f, 0.25f, 0.25f));
            for (var x = -3; x <= 3; x++)
            for (var y = -4; y <= 3; y++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);

            user = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.5f)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            var framing = em.System<PhotoFraming>();
            var center = framing.TileAt(map.Grid.Owner, framing.GetCameraPosition(user));
            var middle = map.GridCoords.Offset((Vector2) center + new Vector2(0.5f));
            // Лампа и преграда за пределами кадра. Их прототипы не должны попасть в фотографию.
            var lamp = em.SpawnEntity(null, middle.Offset(3 * Vector2.UnitX));
            em.EnsureComponent<PointLightComponent>(lamp);
            var blocker = em.SpawnEntity(null, middle.Offset(new Vector2(2, -0.3f)));
            em.EnsureComponent<OccluderComponent>(blocker);
            // Камера видит только грань стены. На её тайле всё равно должна работать привязка.
            em.SpawnEntity("WallSolid", middle.Offset(-Vector2.UnitY));
            em.SpawnEntity("AirlockChapelGlassLocked", middle.Offset(new Vector2(1, -1)));
            // Каркас между камерой и ручкой не перекрывает обзор, стена за ручкой скрывает ключ.
            em.SpawnEntity("MachineFrame", middle.Offset(Vector2.UnitY));
            em.SpawnEntity("Pen", middle);
            em.SpawnEntity("Wrench", middle.Offset(-2 * Vector2.UnitY));
            em.SpawnEntity("FoodBurgerPlain", middle);
            em.SpawnEntity("DrinkColaCan", middle);
            var person = em.SpawnEntity("MobHuman", middle.Offset(-Vector2.UnitX));
            var hat = em.SpawnEntity("ClothingHeadHatChef", middle);
            var tool = em.SpawnEntity("Screwdriver", middle);
            Assert.That(em.System<InventorySystem>().TryEquip(person, hat, "head"), Is.True);
            Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(person, tool), Is.True);
            em.SpawnEntity("Table", middle.Offset(Vector2.UnitX));
            em.SpawnEntity("SheetSteel", middle.Offset(Vector2.UnitX));
        });
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            em.System<Robust.Shared.ComponentTrees.SharedLightTreeSystem>().UpdateTreePositions();
            em.System<OccluderSystem>().UpdateTreePositions();
            Execute();
            var store = em.System<PhotoStoreSystem>();
            link = store.DebugPhoto(user)!.Value;
            var scene = store.Read(user, link)!.Value.Scene;
            Assert.That(scene.LightingEnabled, Is.True);
            Assert.That(scene.Layers.Count(l => l.Prototype == null), Is.EqualTo(2));
            Assert.That(scene.VisibleMask & (1 << 4), Is.Not.Zero);
            Assert.That(scene.Layers.Any(l => l.Prototype == "MachineFrame"), Is.True);
            Assert.That(scene.Layers.Any(l => l.Prototype == "Pen"), Is.True);
            Assert.That(scene.Layers.Any(l => l.Prototype == "Wrench"), Is.False);
            Assert.That(scene.Layers.Select(l => l.Prototype), Does.Contain("FoodBurgerPlain").And.Contain("DrinkColaCan"));
            Assert.That(scene.Layers.Any(l => l.Container == Content.Shared.Body.BodyComponent.ContainerID), Is.True);
            Assert.That(scene.Layers.Any(l => l.Container == "head" && l.Prototype == "ClothingHeadHatChef"), Is.True);
            Assert.That(scene.Layers.Any(l => l.Container != null && l.Prototype == "Screwdriver"), Is.True);
            Assert.That(scene.Frame.EntityStates.Value.Count, Is.GreaterThanOrEqualTo(6));
            Assert.That(scene.Frame.PlayerStates.Value, Is.Empty);
            Assert.That(scene.Frame.ToSequence.Value, Is.Positive);
            Assert.That(store.CanForward(user, link), Is.False);
        });
        await pair.RunTicksSync(20);
        void CheckWallConnection(PhotoReplayControl view)
        {
            var client = pair.Client.EntMan;
            pair.Client.System<IconSmoothSystem>().FrameUpdate(0);
            var wall = client.EntityQuery<IconSmoothComponent, TransformComponent, MetaDataComponent>()
                .Single(entry => entry.Item2.MapID == view.SceneMap && entry.Item3.EntityPrototype?.ID == "WallSolid");
            Assert.That(wall.Item2.Anchored, Is.True);
            Assert.That(wall.Item1.NeighborAxes.Horizontal, Is.True);
        }

        PhotoReplayControl first = null;
        await pair.Client.WaitAssertion(() =>
        {
            first = pair.Client.System<PhotoPreviewSystem>().CurrentScene;
            Assert.That(first, Is.Not.Null);
            Assert.That(first!.LayerCount, Is.GreaterThanOrEqualTo(12));
            CheckWallConnection(first);
            var lights = pair.Client.System<Robust.Shared.Light.LightLevelSystem>();
            var shadow = lights.CalculateLightLevel(new MapCoordinates(new Vector2(1.5f), first.SceneMap));
            var lit = lights.CalculateLightLevel(new MapCoordinates(new Vector2(2.5f, 2.9f), first.SceneMap));
            Assert.That(shadow, Is.EqualTo(0.25f).Within(0.01f));
            Assert.That(lit, Is.GreaterThan(shadow));
        });
        await server.WaitAssertion(() =>
        {
            Execute("replay");
            Assert.That(em.System<PhotoStoreSystem>().DebugPhoto(user), Is.EqualTo(link));
        });
        await pair.RunTicksSync(20);
        await pair.Client.WaitAssertion(() =>
        {
            var second = pair.Client.System<PhotoPreviewSystem>().CurrentScene;
            Assert.That(second, Is.Not.Null.And.Not.SameAs(first));
            Assert.That(second!.LayerCount, Is.EqualTo(first!.LayerCount));
            CheckWallConnection(second);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PhotoSceneCommandCapturesRotatedGridsFromSpace()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        EntityUid user = default;
        var angle = Angle.FromDegrees(37);
        var center = new Vector2(30, 40);
        var pivot = new Vector2(1.5f);
        await server.WaitAssertion(() =>
        {
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = false;
            var transform = em.System<SharedTransformSystem>();
            var maps = em.System<SharedMapSystem>();
            EntityCoordinates At(Vector2 offset) => new(map.MapUid, center + angle.RotateVec(offset));

            user = em.SpawnEntity("MobHuman", At(new Vector2(0, 2)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            transform.SetLocalRotation(user, angle);

            foreach (var side in new[] { -1, 1 })
            {
                var grid = maps.CreateGridEntity(map.MapUid);
                var rotation = Angle.FromDegrees(side * 20);
                transform.SetCoordinates(grid.Owner, At(new Vector2(side, 0) - rotation.RotateVec(new Vector2(0.5f))));
                transform.SetLocalRotation(grid.Owner, angle + rotation);
                maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, map.Tile.Tile);
                em.SpawnEntity(side < 0 ? "Pen" : "Wrench", new EntityCoordinates(grid.Owner, new Vector2(0.5f)));
            }

            em.SpawnEntity("FoodBurgerPlain", At(new Vector2(-1.6f, -1)));
            em.SpawnEntity("DrinkColaCan", At(new Vector2(3.4f, 0)));
            em.SpawnEntity("Crowbar", At(new Vector2(3.6f, 0)));
        });
        await pair.RunTicksSync(10);

        void Execute(params string[] args)
        {
            var host = server.Resolve<Robust.Shared.Console.IConsoleHost>();
            host.AvailableCommands["photoscene"].Execute(host.GetSessionShell(pair.Player!), "photoscene", args);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TransformComponent>(user).GridUid, Is.Null);
            Execute();
            var store = em.System<PhotoStoreSystem>();
            var scene = store.Read(user, store.DebugPhoto(user)!.Value)!.Value.Scene;
            Assert.That(scene.Grids, Has.Length.EqualTo(2));
            Assert.That(scene.Tiles.Count(), Is.EqualTo(2));
            Assert.That(scene.Layers.Any(l => l.Prototype == "FoodBurgerPlain" && l.Grid == -1), Is.True);
            Assert.That(scene.Layers.Any(l => l.Prototype == "DrinkColaCan"), Is.True);
            Assert.That(scene.Layers.Any(l => l.Prototype == "Crowbar"), Is.False);
        });

        void CheckScene()
        {
            var client = pair.Client.EntMan;
            var view = pair.Client.System<PhotoPreviewSystem>().CurrentScene!;
            var transform = client.System<SharedTransformSystem>();
            foreach (var side in new[] { -1, 1 })
            {
                var id = side < 0 ? "Pen" : "Wrench";
                var item = client.EntityQuery<MetaDataComponent, TransformComponent>()
                    .Single(entry => entry.Item2.MapID == view.SceneMap && entry.Item1.EntityPrototype?.ID == id);
                Assert.That(item.Item2.GridUid, Is.Not.Null);
                var world = transform.GetWorldPosition(item.Item2);
                Assert.That(Vector2.Distance(world, pivot + new Vector2(side, 0)), Is.LessThan(0.01f));
                var axis = transform.GetWorldRotation(item.Item2.GridUid!.Value).RotateVec(Vector2.UnitX);
                Assert.That(Vector2.Distance(axis, Angle.FromDegrees(side * 20).RotateVec(Vector2.UnitX)), Is.LessThan(0.01f));
            }
        }

        await pair.RunTicksSync(20);
        await pair.Client.WaitAssertion(CheckScene);
        await server.WaitAssertion(() => Execute("replay"));
        await pair.RunTicksSync(20);
        await pair.Client.WaitAssertion(CheckScene);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GalleryKeepsThumbnailsWhenStateIsRefreshed()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await pair.Client.WaitAssertion(() =>
        {
            var gallery = new Content.Client._Sunrise.CartridgeLoader.Cartridges.PhotoUiFragment();
            var grid = gallery.FindControl<Robust.Client.UserInterface.Controls.GridContainer>("GalleryContainer");
            var first = new PhotoEntry(new PhotoLink(Guid.NewGuid(), Guid.NewGuid()), TimeSpan.Zero);
            var second = new PhotoEntry(new PhotoLink(Guid.NewGuid(), Guid.NewGuid()), TimeSpan.Zero);
            void Update(params PhotoEntry[] photos) =>
                gallery.UpdateState(new PhotoUiState(photos.ToList(), 50, true, false));

            Update(first);
            var thumbnail = grid.GetChild(0);
            void CheckLayout()
            {
                var size = new Vector2(524, 560);
                grid.Measure(size);
                grid.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
                var border = thumbnail.GetChild(0).GetChild(0);
                Assert.That(border.Width, Is.EqualTo(border.Height).Within(3));
                Assert.That(border.Width, Is.InRange(246f, 256f));
            }

            CheckLayout();
            Update(first);
            Assert.That(grid.GetChild(0), Is.SameAs(thumbnail));
            Update(second, first);
            CheckLayout();
            Assert.That(grid.GetChild(1), Is.SameAs(thumbnail));
            Update(first);
            Assert.That(grid.ChildCount, Is.EqualTo(1));
            Assert.That(grid.GetChild(0), Is.SameAs(thumbnail));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReplayKeepsSeasonalAppearanceAndSelectedChassis()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;
        PhotoSnapshot snapshot = null!;
        await pair.Server.WaitAssertion(() =>
        {
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = false;
            var at = map.GridCoords.Offset(new Vector2(0.5f));
            var user = em.SpawnEntity("MobHuman", at);
            var mouse = em.SpawnEntity("MobMouse", at);
            em.System<SharedAppearanceSystem>().SetData(mouse, HolidayVisuals.Holiday, "festive");
            var borg = em.SpawnEntity("PlayerBorgBattery", at);
            var ui = em.System<UserInterfaceSystem>();
            ui.OpenUi(borg, BorgSwitchableTypeUiKey.SelectBorgType, borg);
            ui.RaiseUiMessage(borg, BorgSwitchableTypeUiKey.SelectBorgType,
                new BorgSelectTypeMessage("engineering") { Entity = em.GetNetEntity(borg), Actor = borg });
            var center = em.System<SharedTransformSystem>().ToMapCoordinates(at).Position;
            Assert.That(em.System<PhotoSceneBuilder>().TryBuild(user, center, Angle.Zero, out var scene), Is.True);
            snapshot = scene!;
        });
        await pair.Client.WaitAssertion(() =>
        {
            var uid = pair.Client.System<PhotoReplaySystem>().Restore(snapshot, out var sceneMap, out _);
            Assert.That(uid, Is.Not.Null);
            var client = pair.Client.EntMan;
            var borg = client.EntityQuery<BorgSwitchableTypeComponent, TransformComponent>()
                .Single(e => e.Item2.MapID == sceneMap).Item1;
            Assert.That(borg.SelectedBorgType?.Id, Is.EqualTo("engineering"));
            Assert.That(borg.SelectTypeAction, Is.Null);
            var query = client.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            var festive = false;
            while (query.MoveNext(out var entity, out var meta, out var transform))
            {
                if (transform.MapID == sceneMap && meta.EntityPrototype?.ID == "MobMouse")
                    festive = client.System<SharedAppearanceSystem>().TryGetData<string>(entity,
                        HolidayVisuals.Holiday, out var holiday) && holiday == "festive";
            }
            Assert.That(festive, Is.True);
            client.QueueDeleteEntity(uid.Value);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// На фото видны все отпечатки тайла, а новые шаги после съёмки его не меняют.
    /// </summary>
    [Test]
    public async Task ReplayKeepsFootprints()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;
        var marks = new[]
        {
            new FootprintMark(new Vector2(0.1f, 0.2f), Angle.Zero, "footprint-left-bare-human", Color.Red, false),
            new FootprintMark(new Vector2(-0.2f, 0.1f), Angle.FromDegrees(90), "footprint-right-bare-human", Color.Blue, true),
        };
        PhotoSnapshot snapshot = null!;
        await pair.Server.WaitAssertion(() =>
        {
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = false;
            var at = map.GridCoords.Offset(new Vector2(0.5f));
            var user = em.SpawnEntity("MobHuman", at);
            var footprint = em.GetComponent<FootprintComponent>(em.SpawnEntity("Footstep", at));
            footprint.Marks.AddRange(marks);

            var center = em.System<SharedTransformSystem>().ToMapCoordinates(at).Position;
            Assert.That(em.System<PhotoSceneBuilder>().TryBuild(user, center, Angle.Zero, out var scene), Is.True);
            snapshot = scene!;
            footprint.Marks.Clear();
        });
        await pair.Client.WaitAssertion(() =>
        {
            var uid = pair.Client.System<PhotoReplaySystem>().Restore(snapshot, out var sceneMap, out _);
            Assert.That(uid, Is.Not.Null);
            var client = pair.Client.EntMan;
            var (footprint, sprite, _) = client.EntityQuery<FootprintComponent, Robust.Client.GameObjects.SpriteComponent, TransformComponent>()
                .Single(e => e.Item3.MapID == sceneMap);
            var layers = sprite.AllLayers.Cast<Robust.Client.GameObjects.SpriteComponent.Layer>().ToArray();

            Assert.That(footprint.Marks, Is.EqualTo(marks));
            Assert.That(layers.Select(l => l.State.Name), Is.EqualTo(marks.Select(m => m.State)));
            Assert.That(layers.Select(l => l.Color), Is.EqualTo(marks.Select(m => m.Color)));
            client.QueueDeleteEntity(uid.Value);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DistantFrameIncludesLightBeyondCameraRange()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;
        await pair.Server.WaitAssertion(() =>
        {
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = true;
            var builder = em.System<PhotoSceneBuilder>();
            var user = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.5f)));
            var center = em.System<SharedTransformSystem>().GetWorldPosition(user);
            var lamp = em.SpawnEntity(null, map.GridCoords.Offset(new Vector2(11.5f, 0.5f)));
            var lights = em.System<SharedPointLightSystem>();
            var light = lights.EnsureLight(lamp);
            lights.SetRadius(lamp, 5f, light);
            lights.SetEnabled(lamp, true, light);
            em.System<Robust.Shared.ComponentTrees.SharedLightTreeSystem>().UpdateTreePositions();
            var distant = center + new Vector2(9, 0);
            Assert.That(builder.TryBuild(user, distant, Angle.Zero, out var scene), Is.True);
            Assert.That(scene!.Layers.Any(layer => layer.Prototype == null && layer.Position == new Vector2(3, 1)), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CaptureRequiresInitializedLightTreeOnlyOnLitMaps()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;
        await pair.Server.WaitAssertion(() =>
        {
            var builder = em.System<PhotoSceneBuilder>();
            var user = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.5f)));
            var center = em.System<SharedTransformSystem>().GetWorldPosition(user);
            var lighting = em.GetComponent<MapComponent>(map.MapUid);
            lighting.LightingEnabled = true;
            Assert.That(em.System<Robust.Shared.ComponentTrees.SharedLightTreeSystem>().IsAvailable, Is.True);
            Assert.That(em.HasComponent<Robust.Shared.ComponentTrees.LightTreeComponent>(map.MapUid), Is.True);
            em.RemoveComponent<Robust.Shared.ComponentTrees.LightTreeComponent>(map.MapUid);
            Assert.That(builder.TryBuild(user, center, Angle.Zero, out _, flash: true), Is.False);
            Assert.That(builder.TryBuild(user, center, Angle.Zero, out _), Is.False);
            lighting.LightingEnabled = false;
            Assert.That(builder.TryBuild(user, center, Angle.Zero, out _, flash: true), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task InsideCornerJoinsBothWallsWithoutRevealingContents()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;
        PhotoSnapshot snapshot = null!;
        await pair.Server.WaitAssertion(() =>
        {
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = false;
            var maps = em.System<SharedMapSystem>();
            var transform = em.System<SharedTransformSystem>();
            for (var x = -1; x <= 2; x++)
            for (var y = -1; y <= 2; y++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);

            EntityCoordinates At(int x, int y) => map.GridCoords.Offset(new Vector2(x + 0.5f, y + 0.5f));
            var user = em.SpawnEntity("MobHuman", At(2, 1));
            em.SpawnEntity("WallSolid", At(0, 0));
            em.SpawnEntity("WallSolid", At(0, 1));
            em.SpawnEntity("WallSolid", At(1, 0));
            em.SpawnEntity("WallSolid", At(-1, -1));
            em.SpawnEntity("SignNanotrasen1", At(0, 0));
            em.SpawnEntity("Wrench", At(-1, -1));

            foreach (var angle in new[] { Angle.Zero, Angle.FromDegrees(31) })
            {
                transform.SetLocalRotation(map.Grid.Owner, angle);
                var center = transform.ToMapCoordinates(At(1, 1)).Position;
                Assert.That(em.System<PhotoSceneBuilder>().TryBuild(user, center, angle, out var scene), Is.True);
                snapshot = scene!;
                Assert.That(snapshot.Layers.Count(l => l.Prototype == "WallSolid"), Is.EqualTo(3));
                Assert.That(snapshot.Layers.Any(l => l.Prototype is "Wrench" or "SignNanotrasen1"), Is.False);
                Assert.That(snapshot.Tiles.Any(t => t.Position == new Vector2(0, 2)), Is.True);
            }
        });
        await pair.Client.WaitAssertion(() =>
        {
            var uid = pair.Client.System<PhotoReplaySystem>().Restore(snapshot, out var sceneMap, out _);
            Assert.That(uid, Is.Not.Null);
            pair.Client.System<IconSmoothSystem>().FrameUpdate(0);
            var client = pair.Client.EntMan;
            var walls = client.EntityQuery<IconSmoothComponent, TransformComponent, MetaDataComponent>()
                .Where(e => e.Item2.MapID == sceneMap && e.Item3.EntityPrototype?.ID == "WallSolid");
            Assert.That(walls.Count(e => e.Item1.NeighborAxes.Vertical && e.Item1.NeighborAxes.Horizontal), Is.EqualTo(1));
            client.QueueDeleteEntity(uid.Value);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LongCorridorKeepsFacingWallsAndMounts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;
        PhotoSnapshot snapshot = null!;
        await pair.Server.WaitAssertion(() =>
        {
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = false;
            var maps = em.System<SharedMapSystem>();
            var transform = em.System<SharedTransformSystem>();
            EntityCoordinates At(int x, int y) => map.GridCoords.Offset(new Vector2(x + 0.5f, y + 0.5f));
            var user = em.SpawnEntity("MobHuman", At(0, 0));
            for (var x = 0; x <= 11; x++)
            {
                for (var y = 0; y <= 2; y++)
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                em.SpawnEntity("WallSolid", At(x, 1));
            }

            em.SpawnEntity("APCBasic", At(9, 1));
            var reverse = em.SpawnEntity("APCBasic", At(8, 1));
            transform.SetLocalRotation(reverse, Angle.FromDegrees(180));
            em.SpawnEntity("Wrench", At(9, 2));
            var center = transform.ToMapCoordinates(At(9, 0)).Position;
            Assert.That(em.System<PhotoSceneBuilder>().TryBuild(user, center, Angle.Zero, out var scene), Is.True);
            snapshot = scene!;
            foreach (var x in new[] { 0, 1, 2 })
            {
                Assert.That(snapshot.Layers.Any(l => l.Prototype == "WallSolid" && l.Position == new Vector2(x, 0)), Is.True);
                Assert.That(snapshot.Tiles.Any(t => t.Position == new Vector2(x, 1)), Is.True);
            }
            Assert.That(snapshot.Layers.Single(l => l.Prototype == "APCBasic").Position, Is.EqualTo(new Vector2(1, 0)));
            Assert.That(snapshot.Layers.Any(l => l.Prototype == "Wrench"), Is.False);
            Assert.That(snapshot.Tiles.Any(t => t.Position.Y < 0), Is.False);

            // Свет достаёт только до начала кадра. Дальний край пола не должен стать космосом.
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = true;
            maps.SetAmbientLight(map.MapId, Color.Black);
            var lamp = em.SpawnEntity(null, At(8, 0));
            var lights = em.System<SharedPointLightSystem>();
            var light = lights.EnsureLight(lamp);
            lights.SetRadius(lamp, 1.7f, light);
            lights.SetEnergy(lamp, 3f, light);
            lights.SetEnabled(lamp, true, light);
            em.System<Robust.Shared.ComponentTrees.SharedLightTreeSystem>().UpdateTreePositions();
            em.SpawnEntity("Pen", At(10, 0));
            var markings = em.System<Content.Server.Decals.DecalSystem>();
            var floor = map.GridCoords.Offset(new Vector2(10, 0));
            Assert.That(markings.TryAddDecal("Arrows", floor, out _, Color.Blue), Is.True);
            Assert.That(markings.TryAddDecal("Arrows", floor, out _, Color.Red, cleanable: true), Is.True);
            Assert.That(em.System<PhotoSceneBuilder>().TryBuild(user, center, Angle.Zero, out var dim), Is.True);
            Assert.That(dim!.Tiles.Any(t => t.Position == new Vector2(2, 1)), Is.True);
            Assert.That(dim.Layers.Any(l => l.Prototype == "WallSolid" && l.Position == new Vector2(2, 0)), Is.True);
            Assert.That(dim.Layers.Any(l => l.Prototype == "Pen"), Is.False);
            Assert.That(dim.Decals.Select(d => d.Decal.Color), Is.EqualTo(new Color?[] { Color.Blue }));
        });
        await pair.Client.WaitAssertion(() =>
        {
            var uid = pair.Client.System<PhotoReplaySystem>().Restore(snapshot, out var sceneMap, out _);
            Assert.That(uid, Is.Not.Null);
            var client = pair.Client.EntMan;
            var entities = client.EntityQuery<MetaDataComponent, TransformComponent>().Where(e => e.Item2.MapID == sceneMap);
            Assert.That(entities.Count(e => e.Item1.EntityPrototype?.ID == "APCBasic"), Is.EqualTo(1));
            Assert.That(entities.Count(e => e.Item1.EntityPrototype?.ID == "WallSolid"), Is.GreaterThanOrEqualTo(3));
            client.QueueDeleteEntity(uid.Value);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FrameKeepsPartialWallAndItsDecorations()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;
        PhotoSnapshot snapshot = null!;
        await pair.Server.WaitAssertion(() =>
        {
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = false;
            var maps = em.System<SharedMapSystem>();
            for (var x = 0; x <= 3; x++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            EntityCoordinates At(float x) => map.GridCoords.Offset(new Vector2(x, 0.5f));
            var user = em.SpawnEntity("MobHuman", At(0.5f));
            em.SpawnEntity("WallSolid", At(1.5f));
            em.SpawnEntity("SignNanotrasen1", At(1.5f));
            em.SpawnEntity("Wrench", At(2.5f));
            var decals = em.System<Content.Server.Decals.DecalSystem>();
            var wall = map.GridCoords.Offset(Vector2.UnitX);
            Assert.That(decals.TryAddDecal("Arrows", wall, out _, Color.Red), Is.True);
            Assert.That(decals.TryAddDecal("Arrows", wall, out _, Color.Blue), Is.True);

            var center = em.System<SharedTransformSystem>().ToMapCoordinates(At(2.1f)).Position;
            Assert.That(em.System<PhotoSceneBuilder>().TryBuild(user, center, Angle.Zero, out var scene), Is.True);
            snapshot = scene!;
            Assert.That(snapshot.Layers.Any(l => l.Prototype == "WallSolid"), Is.True);
            Assert.That(snapshot.Layers.Any(l => l.Prototype == "SignNanotrasen1"), Is.True);
            Assert.That(snapshot.Decals.Any(d => d.Decal.Id == "Arrows"), Is.True);
            Assert.That(snapshot.VisibleMask & (1 << 4), Is.Not.Zero);
            Assert.That(snapshot.Layers.Any(l => l.Prototype == "Wrench"), Is.False);

            var transform = em.System<SharedTransformSystem>();
            transform.SetLocalPosition(user, new Vector2(0.5f, 0.75f));
            maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(2, 1), map.Tile.Tile);
            var builder = em.System<PhotoSceneBuilder>();
            Assert.That(builder.TryBuild(user, center, Angle.Zero, out var corner), Is.True);
            Assert.That(corner!.Tiles.Any(t => t.Position == new Vector2(1, 0)), Is.True);
            Assert.That(corner.Layers.Any(l => l.Prototype == "Wrench"), Is.False);

            // Препятствие вне служебного кольца передаётся только как геометрия тени.
            var distant = transform.ToMapCoordinates(At(6.5f)).Position + new Vector2(0, 3);
            Assert.That(builder.TryBuild(user, distant, Angle.Zero, out var far), Is.True);
            Assert.That(far!.Layers.Any(l => l.Prototype == null && l.Position.X < -3), Is.True);
        });
        await pair.Client.WaitAssertion(() =>
        {
            var uid = pair.Client.System<PhotoReplaySystem>().Restore(snapshot, out var sceneMap, out _);
            var eye = PhotoReplayControl.CreateEye(snapshot, sceneMap);
            Assert.That(eye.DrawFov && eye.DrawLight, Is.True);
            Assert.That(eye.Position.Position.X, Is.EqualTo(-0.1f).Within(0.001f));
            Assert.That(eye.Position.Position + eye.Offset, Is.EqualTo(new Vector2(1.5f)));
            Assert.That(uid, Is.Not.Null);
            var client = pair.Client.EntMan;
            var sign = client.EntityQuery<MetaDataComponent, TransformComponent>()
                .Single(e => e.Item2.MapID == sceneMap && e.Item1.EntityPrototype?.ID == "SignNanotrasen1");
            var decals = client.System<Content.Shared.Decals.SharedDecalSystem>()
                .GetDecalsIntersecting(sign.Item2.GridUid!.Value, new Box2(-4, -4, 4, 4));
            var colors = decals.Where(d => d.Decal.Id == "Arrows")
                .OrderBy(d => d.Decal.ZIndex)
                .ThenBy(d => d.Index.Id)
                .Select(d => d.Decal.Color);
            Assert.That(colors, Is.EqualTo(new Color?[] { Color.Red, Color.Blue }));
            client.QueueDeleteEntity(uid.Value);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SceneIsFrozenAndFiltersOccludedItems()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        PhotoSnapshot replay = null!;
        PhotoSnapshot flashReplay = null!;

        await server.WaitAssertion(() =>
        {
            var maps = em.System<SharedMapSystem>();
            var lighting = em.GetComponent<MapComponent>(map.MapUid);
            lighting.LightingEnabled = false;
            for (var x = -1; x <= 3; x++)
            for (var y = -1; y <= 1; y++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);

            EntityCoordinates At(float x, float y = 0.5f) => map.GridCoords.Offset(new Vector2(x, y));
            var user = em.SpawnEntity("MobHuman", At(0.5f));
            var item = em.SpawnEntity("Wrench", At(2.5f));
            var hidden = em.SpawnEntity("Crowbar", At(2.5f, 1.5f));
            em.EnsureComponent<StealthComponent>(hidden);
            var visibility = em.System<PhotoVisibilitySystem>();
            Assert.That(visibility.IsPublic(hidden), Is.True);
            em.System<Content.Shared.Stealth.SharedStealthSystem>().SetVisibility(hidden, -1f);
            Assert.That(visibility.IsPublic(hidden), Is.False);
            var builder = em.System<PhotoSceneBuilder>();
            var transform = em.System<SharedTransformSystem>();
            var center = transform.ToMapCoordinates(At(2.5f)).Position;
            var angle = transform.GetWorldRotation(map.Grid.Owner);
            PhotoSnapshot Capture()
            {
                Assert.That(builder.TryBuild(user, center, angle, out var result), Is.True);
                return result!;
            }

            var person = em.SpawnEntity("MobHuman", At(3.5f));
            var mask = em.SpawnEntity("ClothingMaskGas", At(3.5f));
            Assert.That(em.System<InventorySystem>().TryEquip(person, mask, "mask"), Is.True);
            Assert.That(em.System<PhotoVisibilitySystem>().CanSee(user), Is.True);
            Assert.That(em.GetComponent<TransformComponent>(user).ParentUid, Is.EqualTo(map.Grid.Owner));
            Assert.That(map.Grid.Comp.TileSize, Is.EqualTo(1));
            var origin = transform.GetMapCoordinates(user);
            var point = transform.GetMapCoordinates(item);
            Assert.That(em.System<Robust.Shared.Light.LightLevelSystem>().CalculateLightLevel(point), Is.GreaterThan(0.1f));
            Assert.That(em.System<PhotoVisibilitySystem>().Visible(origin, point), Is.True);
            var table = em.SpawnEntity("Table", At(2.5f));
            var pen = em.SpawnEntity("Pen", At(2.75f));
            var corgi = em.SpawnEntity("MobCorgi", At(3.5f, 1.5f));
            // Хранилище отделяет состояния реплея от изменяемых коллекций мира при записи.
            var store = em.System<PhotoStoreSystem>();
            Assert.That(store.TryStore(user, PhotoSource.Debug, Capture(), out var link), Is.True);
            var first = store.Read(user, link)!.Value.Scene;
            Assert.That(first.Version, Is.EqualTo(PhotoSnapshot.CurrentVersion));
            Assert.That(first.Tiles.Count(), Is.EqualTo(15));
            Assert.That(first.Layers.Single(l => l.Prototype == "Pen").Position, Is.EqualTo(new Vector2(1.25f, 1)));
            Assert.That(first.Layers.Any(l => l.Prototype == "Table"), Is.True);
            Assert.That(first.Layers.Any(l => l.Prototype == "MobCorgi"), Is.True);
            em.DeleteEntity(table);
            em.DeleteEntity(pen);
            em.DeleteEntity(corgi);
            byte[] Bytes(PhotoSnapshot snapshot)
            {
                using var buffer = new MemoryStream();
                server.Resolve<IRobustSerializer>().SerializeDirect(buffer, snapshot);
                return buffer.ToArray();
            }

            var bytes = Bytes(first);
            using var input = new MemoryStream(bytes);
            pair.Client.Resolve<IRobustSerializer>().DeserializeDirect(input, out PhotoSnapshot received);
            replay = received;
            Assert.That(received.Layers, Is.EqualTo(first.Layers));
            Assert.That(received.Tiles, Is.EqualTo(first.Tiles));
            Assert.That(received.ViewerOffset, Is.EqualTo(first.ViewerOffset));
            Assert.That(received.VisibleMask, Is.EqualTo(first.VisibleMask));
            Assert.That(first.Layers.Any(item => item.Container == "mask"), Is.True);
            em.System<SharedTransformSystem>().SetLocalRotation(person, Angle.FromDegrees(90));
            em.DeleteEntity(mask);
            Assert.That(Capture().Layers.Any(item => item.Container == "mask"), Is.False);
            Assert.That(first.Layers.Any(l => l.Prototype == "Wrench"), Is.True);
            Assert.That(first.Layers.Any(l => l.Prototype == "Crowbar"), Is.False);
            var cornerItem = em.SpawnEntity("Crowbar", At(2.5f, 1.5f));
            Assert.That(Capture().Layers.Any(l => l.Prototype == "Crowbar"), Is.True);
            var wall = em.SpawnEntity("WallSolid", At(1.5f));
            var blocked = Capture();
            Assert.That(blocked.Layers.Any(l => l.Prototype == "Wrench"), Is.False);
            Assert.That(blocked.VisibleMask & (1 << 4), Is.Zero);
            Assert.That(blocked.Layers.Any(l => l.Prototype == "Crowbar"), Is.False);
            em.DeleteEntity(wall);
            em.DeleteEntity(cornerItem);

            var door = em.SpawnEntity("Airlock", At(1.5f));
            var doors = em.System<SharedDoorSystem>();
            doors.OnPartialOpen(door);
            doors.SetState(door, DoorState.Open);
            var open = Capture();
            Assert.That(open.Layers.Any(l => l.Visual == PhotoVisual.OpenDoor), Is.True);
            doors.SetState(door, DoorState.Closing);
            Assert.That(doors.OnPartialClose(door), Is.True);
            doors.SetState(door, DoorState.Closed);
            var closed = Capture();
            Assert.That(closed.Layers.Any(l => l.Visual == PhotoVisual.ClosedDoor), Is.True);
            Assert.That(closed.Layers.Any(l => l.Prototype == "Wrench"), Is.False);
            Assert.That(open.Layers.Any(l => l.Visual == PhotoVisual.OpenDoor), Is.True);
            em.DeleteEntity(door);
            em.DeleteEntity(item);
            em.DeleteEntity(person);
            Assert.That(Bytes(store.Read(user, link)!.Value.Scene), Is.EqualTo(bytes));
            store.Release(link);
            Assert.That(first.Layers.Any(l => l.Prototype == "Wrench"), Is.True);
            Assert.That(Capture().Layers.Any(l => l.Prototype == "Wrench"), Is.False);
            lighting.LightingEnabled = true;
            maps.SetAmbientLight(map.MapId, Color.Black);
            Assert.That(builder.TryBuild(user, center, angle, out _), Is.False);
            em.SpawnEntity("Pen", At(2.5f));
            Assert.That(builder.TryBuild(user, center, angle, out var flashed, flash: true), Is.True);
            Assert.That(flashed!.Layers.Any(l => l.Prototype == "Pen"), Is.True);
            Assert.That(flashed.Layers.Any(l => l.Prototype == "Crowbar"), Is.False);
            Assert.That(flashed.AmbientLight, Is.EqualTo(Color.Black));
            flashReplay = flashed;
            Assert.That(builder.TryBuild(user, center, angle, out _), Is.False);
            lighting.LightingEnabled = false;
            server.Resolve<IConfigurationManager>().SetCVar(SunriseCCVars.PhotoCandidates, 128);
            for (var i = 0; i < 129; i++)
                em.SpawnEntity("Wrench", At(2.5f));
            Assert.That(builder.TryBuild(user, center, angle, out var overBudget), Is.False);
            Assert.That(overBudget, Is.Null);
        });
        await pair.Client.WaitAssertion(() =>
        {
            var mapUid = pair.Client.System<PhotoReplaySystem>().Restore(replay, out _, out var count);
            Assert.That(mapUid, Is.Not.Null);
            var client = pair.Client.EntMan;
            Assert.That(client.EntityQuery<Content.Shared.SSDIndicator.SSDIndicatorComponent, TransformComponent>()
                .Any(e => e.Item2.MapID == client.GetComponent<TransformComponent>(mapUid.Value).MapID), Is.False);
            client.QueueDeleteEntity(mapUid.Value);
            var lit = pair.Client.System<PhotoReplaySystem>().Restore(flashReplay, out var flashMap, out _);
            Assert.That(lit, Is.Not.Null);
            var light = pair.Client.System<Robust.Shared.Light.LightLevelSystem>();
            Assert.That(light.CalculateLightLevel(new MapCoordinates(new Vector2(1.5f), flashMap)), Is.GreaterThan(0.1f));
            client.QueueDeleteEntity(lit.Value);
            Assert.That(count, Is.GreaterThanOrEqualTo(replay.Tiles.Count() + replay.Layers.Count()));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PhotoPreservesHumanoidSexScaleBuckledMobAndDisguise()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        PhotoSnapshot snapshot = null!;
        await server.WaitAssertion(() =>
        {
            em.GetComponent<MapComponent>(map.MapUid).LightingEnabled = false;
            var transform = em.System<SharedTransformSystem>();
            var builder = em.System<PhotoSceneBuilder>();
            var buckle = em.System<Content.Shared.Buckle.SharedBuckleSystem>();
            var humanoid = em.System<Content.Shared.Humanoid.HumanoidProfileSystem>();
            var sunriseProfile = em.System<Content.Shared._Sunrise.Humanoid.SunriseHumanoidProfileSystem>();
            var scaleVisuals = em.System<Content.Shared.Sprite.SharedScaleVisualsSystem>();
            var hands = em.System<SharedHandsSystem>();
            var containers = em.System<Robust.Shared.Containers.SharedContainerSystem>();

            EntityCoordinates At(float x, float y) => map.GridCoords.Offset(new Vector2(x, y));
            var viewer = em.SpawnEntity("MobHuman", At(0.5f, 0.5f));
            var center = transform.ToMapCoordinates(At(2.5f, 0.5f)).Position;

            // 1. Персонаж, сидящий на стуле, с женским полом и нестандартным ростом/масштабом.
            var chair = em.SpawnEntity("ChairWood", At(2.5f, 0.5f));
            var seated = em.SpawnEntity("MobHuman", At(2.5f, 0.5f));
            humanoid.ApplyProfileTo(seated, Content.Shared.Preferences.HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithSex(Content.Shared.Humanoid.Sex.Female));
            sunriseProfile.ApplyProfileData(seated,
                Content.Shared._Sunrise.Humanoid.SunriseHumanoidProfileDefaults.DefaultVoice,
                Content.Shared._Sunrise.Humanoid.SunriseHumanoidProfileDefaults.DefaultBodyType,
                0.9f, 0.8f);
            scaleVisuals.SetSpriteScale(seated, new Vector2(0.95f, 0.85f));
            Assert.That(buckle.TryBuckle(seated, seated, chair), Is.True);
            Assert.That(em.GetComponent<TransformComponent>(seated).ParentUid, Is.EqualTo(chair));

            // 2. Замаскированный абдуктор (в кадре должен отобразиться его снимок внешности, но с предметом из его рук).
            var disguised = em.SpawnEntity("MobHuman", At(2.5f, 1.5f));
            var heldPen = em.SpawnEntity("Pen", At(2.5f, 1.5f));
            Assert.That(hands.TryPickupAnyHand(disguised, heldPen), Is.True);
            var victim = em.SpawnEntity("MobHuman", At(9.5f, 9.5f));
            humanoid.ApplyProfileTo(victim, Content.Shared.Preferences.HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithSex(Content.Shared.Humanoid.Sex.Female));
            sunriseProfile.ApplyProfileData(victim,
                Content.Shared._Sunrise.Humanoid.SunriseHumanoidProfileDefaults.DefaultVoice,
                Content.Shared._Sunrise.Humanoid.SunriseHumanoidProfileDefaults.DefaultBodyType,
                1f, 0.75f);
            var projection = em.SpawnEntity("AbductorVestProjection", At(2.5f, 1.5f));
            transform.SetParent(projection, disguised);
            var projContainer = containers.EnsureContainer<Robust.Shared.Containers.Container>(projection, "abductor-projection-source");
            Assert.That(containers.Insert(victim, projContainer, force: true), Is.True);
            var comp = em.EnsureComponent<Content.Shared._Sunrise.Antags.Abductor.AbductorDisguisedComponent>(disguised);
            comp.Projection = projection;
            comp.Snapshot = victim;

            Assert.That(builder.TryBuild(viewer, center, Angle.Zero, out var built), Is.True);
            snapshot = built!;
            Assert.That(snapshot.Frame, Is.Not.Null);

            // В снапшоте есть сам фотограф (viewer), сидящий персонаж, замаскированный абдуктор, стул и ручка в руках абдуктора.
            var layers = snapshot.ReplayLayers().ToList();
            Assert.That(layers.Any(l => l.Layer.Prototype == "ChairWood"), Is.True);
            Assert.That(layers.Any(l => l.Layer.Prototype == "Pen"), Is.True);
            Assert.That(layers.Count(l => l.Layer.Prototype == "MobHuman"), Is.EqualTo(3));

            // Никаких служебных компонентов маскировки абдуктора в снапшоте быть не должно.
            var factory = server.ResolveDependency<IComponentFactory>();
            var disguiseId = factory.GetRegistration<Content.Shared._Sunrise.Antags.Abductor.AbductorDisguisedComponent>().NetID!.Value;
            var sexId = factory.GetRegistration<Content.Shared.Humanoid.HumanoidProfileComponent>().NetID!.Value;
            var sunriseProfileId = factory.GetRegistration<Content.Shared._Sunrise.Humanoid.SunriseHumanoidProfileComponent>().NetID!.Value;
            var scaleId = factory.GetRegistration<Content.Shared.Sprite.ScaleVisualsComponent>().NetID!.Value;
            foreach (var (_, state) in layers)
                Assert.That(state.ComponentChanges.Value.Any(c => c.NetID == disguiseId), Is.False);

            var humanStates = layers.Where(l => l.Layer.Prototype == "MobHuman").ToList();
            Assert.That(humanStates.All(l => l.State.ComponentChanges.Value.Any(c => c.NetID == sexId)), Is.True);
            Assert.That(humanStates.All(l => l.State.ComponentChanges.Value.Any(c => c.NetID == sunriseProfileId)), Is.True);
            Assert.That(humanStates.Any(l => l.State.ComponentChanges.Value.Any(c => c.NetID == scaleId)), Is.True);
        });
        await pair.Client.WaitAssertion(() =>
        {
            var mapUid = pair.Client.System<PhotoReplaySystem>().Restore(snapshot, out var replayMap, out _);
            Assert.That(mapUid, Is.Not.Null);
            var client = pair.Client.EntMan;
            var replayMapId = client.GetComponent<TransformComponent>(mapUid!.Value).MapID;
            var humans = client.EntityQuery<Content.Shared.Humanoid.HumanoidProfileComponent,
                Content.Shared._Sunrise.Humanoid.SunriseHumanoidProfileComponent, TransformComponent>()
                .Where(e => e.Item3.MapID == replayMapId)
                .ToList();
            Assert.That(humans, Has.Count.EqualTo(3));
            Assert.That(humans.Count(h => h.Item1.Sex == Content.Shared.Humanoid.Sex.Female), Is.EqualTo(2));
            Assert.That(humans.Any(h => MathF.Abs(h.Item2.Height - 0.8f) < 0.001f), Is.True);
            Assert.That(humans.Any(h => MathF.Abs(h.Item2.Height - 0.75f) < 0.001f), Is.True);
            client.QueueDeleteEntity(mapUid.Value);
        });
        await pair.CleanReturnAsync();
    }
}
