using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.VentCraw;
using Content.Client.SubFloor;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Sunrise.VentCraw;
using Content.Shared._Sunrise.VentCraw.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Eye;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Components;
using Content.Shared.SubFloor;
using Content.Shared.Verbs;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Shared;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._Sunrise.VentCraw;

public sealed class VentCrawVisibilityTest : VentCrawTest
{
    [Test]
    public async Task VisibilityFollowsPassengerThroughEntryMovementAndForcedRemoval()
    {
        await OverrideCVar(Side.Server, CVars.NetPVS, true);
        // Клиент выполняет несколько тиков предсказания до обработки команды сервером.
        await OverrideCVar(Side.Client, CVars.NetPredictTickBias, 7);
        await Pair.CreateTestMap(true, "FloorSteel");
        var overlays = Client.ResolveDependency<IOverlayManager>();
        var subfloor = Client.System<SubFloorHideSystem>();
        EntityUid entry = default, user = default, pipe = default, holder = default;
        var initial = 0;
        await Server.WaitPost(() =>
        {
            entry = Pipe("GasVentPump", 0, 0);
            pipe = Pipe("GasPipeStraight", 0, -1);
            user = Crawler(entry);
            SEntMan.GetComponent<VentCrawlerComponent>(user).EnterDelay = 0.1f;
            Server.PlayerMan.SetAttachedEntity(ServerSession!, user);
        });
        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            initial = SEntMan.GetComponent<EyeComponent>(user).VisibilityMask;
            Assert.That(initial & (int) VisibilityFlags.Subfloor, Is.Zero);
            Assert.That(SEntMan.GetComponent<SubFloorHideComponent>(pipe).IsUnderCover);
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(subfloor.ShowVentPipe, Is.False);
            Assert.That(overlays.HasOverlay<VentCrawOverlay>(), Is.False);
        });

        await Server.WaitPost(() =>
        {
            var verbs = Server.System<SharedVerbSystem>().GetLocalVerbs(entry, user, typeof(AlternativeVerb));
            verbs.Single(v => v.Text == Loc.GetString("comp-climbable-verb-climb")).Act!.Invoke();
        });
        await Pair.RunTicksSync(15);
        await Server.WaitAssertion(() =>
        {
            holder = SEntMan.GetComponent<BeingVentCrawComponent>(user).Holder;
            Assert.That(SEntMan.GetComponent<EyeComponent>(user).VisibilityMask, Is.EqualTo(initial | (int) VisibilityFlags.Subfloor));
            Assert.That(SEntMan.GetComponent<RelayInputMoverComponent>(user).RelayEntity, Is.EqualTo(holder));
        });
        await Server.WaitPost(() => SEntMan.RemoveComponent<VentCrawlerComponent>(user));
        await Pair.RunTicksSync(5);
        var interaction = new InteractionAttemptEvent(user, entry);
        await Server.WaitPost(() => SEntMan.EventBus.RaiseLocalEvent(user, ref interaction));
        Assert.That(interaction.Cancelled);

        var clientPipe = Pair.ToClientUid(pipe);
        var clientHolder = Pair.ToClientUid(holder);
        await Client.WaitAssertion(() =>
        {
            Assert.That(overlays.HasOverlay<VentCrawOverlay>());
            Assert.That(subfloor.ShowVentPipe);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientPipe).Visible);
        });

        var sprite = CEntMan.GetComponent<SpriteComponent>(clientPipe);
        var revealedDepth = sprite.DrawDepth;
        var originalDepth = CEntMan.GetComponent<SubFloorHideComponent>(clientPipe).OriginalDrawDepth;
        Assert.That(originalDepth, Is.Not.Null);
        await Client.WaitPost(() =>
        {
            var appearance = Client.System<AppearanceSystem>();
            appearance.OnChangeData(clientPipe, sprite);
            appearance.OnChangeData(clientPipe, sprite);
        });
        await Client.WaitAssertion(() => Assert.That(sprite.DrawDepth, Is.EqualTo(revealedDepth)));
        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, null));
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(subfloor.ShowVentPipe, Is.False);
            Assert.That(overlays.HasOverlay<VentCrawOverlay>(), Is.False);
        });
        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, user));
        await Pair.RunTicksSync(6);
        await Client.WaitAssertion(() =>
        {
            Assert.That(overlays.HasOverlay<VentCrawOverlay>());
            Assert.That(subfloor.ShowVentPipe);
        });

        await SetMovement(BoundKeyState.Down);
        await Pair.RunTicksSync(2);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.GetComponent<TransformComponent>(clientHolder).LocalPosition.Y, Is.LessThan(0.5f));
        });
        await Server.WaitAssertion(() => Assert.That(Holder(holder).NextTube, Is.Null));
        await SetMovement(BoundKeyState.Up);
        await Pair.RunTicksSync(15);
        await Server.WaitAssertion(() => Assert.That(Holder(holder).CurrentTube, Is.EqualTo(pipe)));
        await Client.WaitAssertion(() =>
        {
            var component = CEntMan.GetComponent<VentCrawHolderComponent>(clientHolder);
            Assert.That(component.CurrentTube, Is.EqualTo(clientPipe));
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientPipe).Visible);
        });

        // Второй источник видимости должен пережить извлечение из контейнера.
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TrayScannerUserComponent>(user);
            Server.System<SharedContainerSystem>().Remove(user, Holder(holder).Container, force: true);
        });
        await Pair.RunTicksSync(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<EyeComponent>(user).VisibilityMask, Is.EqualTo(initial | (int) VisibilityFlags.Subfloor));
            Assert.That(SEntMan.HasComponent<BeingVentCrawComponent>(user), Is.False);
            Assert.That(SEntMan.HasComponent<RelayInputMoverComponent>(user), Is.False);
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(user).CanCollide);
            Assert.That(SEntMan.EntityExists(holder), Is.False);
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(subfloor.ShowVentPipe, Is.False);
            Assert.That(overlays.HasOverlay<VentCrawOverlay>(), Is.False);
            Assert.That(sprite.DrawDepth, Is.EqualTo(originalDepth));
        });

        await Server.WaitPost(() =>
        {
            SEntMan.RemoveComponent<TrayScannerUserComponent>(user);
            Server.System<SharedEyeSystem>().RefreshVisibilityMask(user);
        });
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<EyeComponent>(user).VisibilityMask, Is.EqualTo(initial)));
    }

    [TestCase("FloorSteel", false)]
    [TestCase("Plating", true)]
    public async Task OnlyConnectedPipesAreShownUntilExit(string floor, bool uncovered)
    {
        await Pair.CreateTestMap(true, floor);
        EntityUid entry = default, branch = default, parallel = default, target = default;
        EntityUid separate = default, bridge = default, user = default, holder = default;
        await Server.WaitPost(() =>
        {
            entry = Pipe("GasVentPumpAlt2", 0, 0);
            branch = Pipe("GasPipeFourwayAlt2", 0, -1);
            parallel = Pipe("GasPipeStraightAlt1", 0, -1, 90);
            separate = Pipe("GasPipeStraightAlt2", -2, -1, 90);
            Pipe("GasPipeManifold", 0, -2);
            target = Pipe("GasPipeStraightAlt1", 0, -3);
            user = Crawler(entry);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, user);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitPost(() => holder = Enter(entry, user));
        await Pair.RunTicksSync(10);

        var clientBranch = Pair.ToClientUid(branch);
        var clientParallel = Pair.ToClientUid(parallel);
        var clientTarget = Pair.ToClientUid(target);
        var clientSeparate = Pair.ToClientUid(separate);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientBranch).Visible);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientTarget).Visible);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientParallel).Visible, Is.False);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientSeparate).Visible, Is.False);
            Assert.That(CEntMan.GetComponent<SubFloorHideComponent>(clientParallel).OriginalDrawDepth, Is.Null);
        });

        // Пассажир стоит на месте, пока рядом соединяют и снова разделяют две сети.
        await Server.WaitPost(() => bridge = Pipe("GasPipeStraightAlt2", -1, -1, 90));
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientSeparate).Visible);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientParallel).Visible, Is.False);
        });
        await Server.WaitPost(() => SEntMan.DeleteEntity(bridge));
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientSeparate).Visible, Is.False);
            Assert.That(CEntMan.GetComponent<SubFloorHideComponent>(clientSeparate).OriginalDrawDepth, Is.Null);
        });

        await Server.WaitPost(() => Server.System<SharedContainerSystem>().Remove(user, Holder(holder).Container, force: true));
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientBranch).Visible, Is.EqualTo(uncovered));
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientParallel).Visible, Is.EqualTo(uncovered));
            Assert.That(CEntMan.GetComponent<SpriteComponent>(clientSeparate).Visible, Is.EqualTo(uncovered));
        });
    }

    [Test]
    public void PassengerFollowsLayerOffsetThroughManifold()
    {
        var holder = new VentCrawHolderComponent
        {
            Layer = AtmosPipeLayer.Tertiary,
            NextLayer = AtmosPipeLayer.Secondary,
            NextTube = new EntityUid(1),
            Direction = PipeDirection.South,
        };

        var center = new Vector2(0.5f, -1.5f);
        var target = center - Vector2.UnitY;
        var start = VentCrawOverlay.GetMarkerPosition(center, center, holder);
        var midway = VentCrawOverlay.GetMarkerPosition(center - Vector2.UnitY * 0.2f, center, holder) - center;
        var end = VentCrawOverlay.GetMarkerPosition(target, center, holder);
        Assert.That(start, Is.EqualTo(center - new Vector2(7f / 32)));
        Assert.That(midway.X, Is.EqualTo(midway.Y).Within(0.0001f));
        Assert.That(midway.X, Is.InRange(-7f / 32, 7f / 32));
        Assert.That(Vector2.Distance(end, target + new Vector2(7f / 32)), Is.LessThan(0.0001f));
    }

    [Test]
    public void PassengerSpriteFollowsScreenDirectionAndZoom()
    {
        var pixels = EyeManager.PixelsPerMeter;
        var normal = Matrix3x2.CreateScale(pixels, -pixels);
        var rotated = Matrix3x2.CreateRotation(MathF.PI / 2) * normal * Matrix3x2.CreateScale(2);
        Assert.That(VentCrawOverlay.GetSpriteView(normal, PipeDirection.None), Is.EqualTo((Direction.South, 0.5f)));
        Assert.That(VentCrawOverlay.GetSpriteView(normal, PipeDirection.East), Is.EqualTo((Direction.East, 0.5f)));
        Assert.That(VentCrawOverlay.GetSpriteView(rotated, PipeDirection.East), Is.EqualTo((Direction.North, 1f)));
    }

    private async Task SetMovement(BoundKeyState state)
    {
        await Client.WaitPost(() =>
        {
            var key = EngineKeyFunctions.MoveDown;
            var id = Client.ResolveDependency<IInputManager>().NetworkBindMap.KeyFunctionID(key);
            var message = new ClientFullInputCmdMessage(CGameTiming.CurTick, CGameTiming.TickFraction, id)
            {
                State = state,
                Coordinates = TestMap!.CGridCoords,
            };
            Client.System<InputSystem>().HandleInputCommand(Client.Session, key, message);
        });
    }
}
