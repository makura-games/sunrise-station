using System.Linq;
using System.Numerics;
using Content.Client.Clickable;
using Content.Client.Examine;
using Content.Client.Gameplay;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Shared.Map;
using Content.Client._Sunrise.ClockworkCult;
using Content.Client._Sunrise.Disguise;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Analyzers;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkVisualizersTest
{
    [TestCase("SunriseAltarCredence")]
    [TestCase("SunriseRatvarWorkshop")]
    [TestCase("SunriseCogscarabFabricator")]
    public async Task DisguisedStructureIsSelectedByCursorHitTest(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid target = default, user = default;
        var originalBody = await ClockworkTestSetup.Post(server, () => pair.Player!.AttachedEntity);
        await server.WaitPost(() =>
        {
            target = server.EntMan.SpawnEntity(prototype, map.GridCoords);
            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(-1.5f, -1.5f)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
        });
        await pair.RunTicksSync(10);
        await client.WaitPost(() => client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
        await pair.RunTicksSync(5);
        var uid = client.EntMan.GetEntity(server.EntMan.GetNetEntity(target));
        var player = client.EntMan.GetEntity(server.EntMan.GetNetEntity(user));
        try
        {
            foreach (var mask in new[] { "TableBrass", "TableWood", "Rack", "Girder" })
            {
                await client.WaitPost(() =>
                {
                    var appearance = client.System<AppearanceSystem>();
                    appearance.SetData(uid, DisguiseVisuals.PrototypeId, mask);
                    appearance.SetData(uid, DisguiseVisuals.Disguised, true);
                    appearance.OnChangeData(uid, client.EntMan.GetComponent<SpriteComponent>(uid));
                    client.System<Robust.Client.ComponentTrees.SpriteTreeSystem>().FrameUpdate(0);
                    // В headless нет размеров окна; ExamineAttempt по-прежнему проверяется.
                    client.EntMan.GetComponent<Content.Shared.Examine.ExaminerComponent>(player).CheckInRangeUnOccluded = false;
                });
                await client.WaitAssertion(() =>
                {
                    var sprite = client.EntMan.GetComponent<SpriteComponent>(uid);
                    var transforms = client.System<SharedTransformSystem>();
                    var position = transforms.GetMapCoordinates(uid);
                    var eye = client.ResolveDependency<IEyeManager>().CurrentEye;
                    var gameplay = (GameplayStateBase) client.ResolveDependency<IStateManager>().CurrentState;
                    Assert.That(client.System<SpriteSystem>().LayerMapTryGet((uid, sprite), DisguiseVisualLayers.Disguise, out var disguiseLayer, false), Is.True);
                    Assert.That(sprite[disguiseLayer].Visible, Is.True);
                    var anyHit = false;
                    EntityUid? selected = null;
                    for (var x = -0.4f; x <= 0.4f && selected == null; x += 0.1f)
                    for (var y = -0.4f; y <= 0.4f && selected == null; y += 0.1f)
                    {
                        var cursor = new MapCoordinates(position.Position + new Vector2(x, y), position.MapId);
                        if (client.System<ClickableSystem>().CheckClick((uid, null, sprite, null), cursor.Position,
                                eye, false, out _, out _, out _))
                        {
                            anyHit = true;
                            selected = gameplay.GetClickedEntity(cursor, eye);
                        }
                    }
                    Assert.That(anyHit, Is.True, $"{mask}: RSI hit-test, state={sprite[disguiseLayer].RsiState}, RSI={sprite[disguiseLayer].Rsi?.Path}");
                    Assert.That(selected, Is.EqualTo(uid), $"{prototype} as {mask}: cursor target UID");
                    Assert.That(client.System<ExamineSystem>().CanExamine(player, uid), Is.True);
                });
            }
            await client.WaitPost(() =>
            {
                var em = client.EntMan;
                var sprites = client.System<SpriteSystem>();
                var coords = em.GetComponent<TransformComponent>(uid).Coordinates;
                var wall = em.SpawnEntity("WallSolid", coords);
                var item = em.SpawnEntity("Crowbar", coords);
                var wallSprite = em.GetComponent<SpriteComponent>(wall);
                var itemSprite = em.GetComponent<SpriteComponent>(item);
                sprites.SetDrawDepth((item, itemSprite), wallSprite.DrawDepth - 1);
                var verbs = client.System<Content.Client.Verbs.VerbSystem>();
                client.ResolveDependency<IEyeManager>().CurrentEye.DrawFov = true;
                var position = client.System<SharedTransformSystem>().GetMapCoordinates(wall);
                client.System<Robust.Client.ComponentTrees.SpriteTreeSystem>().FrameUpdate(0);
                Assert.That(verbs.TryGetEntityMenuEntities(position, out var hidden), Is.True);
                Assert.That(hidden, Does.Not.Contain(item), "closed wall covers the item");
                sprites.SetDrawDepth((item, itemSprite), wallSprite.DrawDepth + 1);
                Assert.That(verbs.TryGetEntityMenuEntities(position, out var visible), Is.True);
                Assert.That(visible, Does.Contain(item), "a sprite rendered above the wall remains available");
                sprites.SetDrawDepth((item, itemSprite), wallSprite.DrawDepth - 1);
                em.AddComponent<Content.Shared.Wall.WallMountComponent>(item);
                Assert.That(verbs.TryGetEntityMenuEntities(position, out var mounted), Is.True);
                Assert.That(mounted, Does.Contain(item));
                em.DeleteEntity(item);
                em.DeleteEntity(wall);
                var diagonalCoords = new EntityCoordinates(map.CGridUid, 0.5f, 0.5f);
                wall = em.SpawnEntity("WallMiningDiagonal", diagonalCoords);
                item = em.SpawnEntity("Crowbar", diagonalCoords);
                itemSprite = em.GetComponent<SpriteComponent>(item);
                sprites.SetScale((item, itemSprite), new Vector2(0.25f));
                client.System<SharedTransformSystem>().SetCoordinates(item, diagonalCoords.Offset(new Vector2(-0.2f, 0.2f)));
                sprites.SetDrawDepth((item, itemSprite), em.GetComponent<SpriteComponent>(wall).DrawDepth - 1);
                client.System<Robust.Client.ComponentTrees.SpriteTreeSystem>().FrameUpdate(0);
                var exposedPosition = client.System<SharedTransformSystem>().GetMapCoordinates(item);
                var emWall = em.GetComponent<TransformComponent>(wall);
                var emItem = em.GetComponent<TransformComponent>(item);
                var maps = client.System<SharedMapSystem>();
                Assert.That(maps.TryFindGridAt(exposedPosition, out var foundGrid, out var foundGridComp), Is.True);
                Assert.That(emItem.GridUid, Is.EqualTo(foundGrid));
                Assert.That(emWall.GridUid, Is.EqualTo(foundGrid));
                Assert.That(em.GetComponent<OccluderComponent>(wall).Enabled, Is.True);
                Assert.That(em.HasComponent<Content.Shared.Wall.WallComponent>(wall), Is.True);
                Assert.That(verbs.TryGetEntityMenuEntities(exposedPosition, out var exposed), Is.True);
                Assert.That(exposed, Does.Contain(item), "the exposed half of a diagonal wall remains available");
                em.DeleteEntity(item);
                em.DeleteEntity(wall);
            });
        }
        finally
        {
            await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, originalBody));
        }
        await pair.CleanReturnAsync();
    }

    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  id: SunriseTestDisguiseTexture
  components:
  - type: Sprite
    layers:
    - texture: Interface/VerbIcons/refresh.svg.192dpi.png

- type: entity
  id: SunriseTestDisguiseWithoutSprite
""";

    [TestCase("TableWood")]
    [TestCase("WallSolid")]
    [TestCase("SunriseTestDisguiseTexture")]
    [TestCase("SunriseTestDisguiseWithoutSprite")]
    public async Task DisguiseUsesPrototypeIconAndRestoresVisibleLayers(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitPost(() =>
        {
            var em = client.EntMan;
            var sprites = client.System<SpriteSystem>();
            var appearance = client.System<AppearanceSystem>();
            var uid = em.SpawnEntity("ChairWood", Robust.Shared.Map.MapCoordinates.Nullspace);
            var sprite = em.GetComponent<SpriteComponent>(uid);
            em.EnsureComponent<AppearanceComponent>(uid);
            em.AddComponent<DisguisableComponent>(uid);
            var visible = sprite.AllLayers.Where(layer => layer.Visible).ToArray();
            Assert.That(visible, Is.Not.Empty);
            var hiddenIndex = sprites.LayerMapReserve((uid, sprite), "test-hidden");
            sprites.LayerSetVisible((uid, sprite), hiddenIndex, false);
            var hidden = sprite[hiddenIndex];
            appearance.SetData(uid, DisguiseVisuals.PrototypeId, prototype);
            appearance.SetData(uid, DisguiseVisuals.Disguised, true);
            appearance.OnChangeData(uid, sprite);

            Assert.That(sprites.LayerMapTryGet((uid, sprite), DisguiseVisualLayers.Disguise, out var disguiseIndex, false), Is.True);
            var disguise = sprite[disguiseIndex];
            Assert.That(disguise.Visible, Is.True);
            Assert.That(visible.All(layer => !layer.Visible), Is.True);
            Assert.That(hidden.Visible, Is.False);
            var expected = sprites.GetPrototypeIcon(client.ProtoMan.Index<EntityPrototype>(prototype)).Default;
            if (client.ProtoMan.Index<EntityPrototype>(prototype).TryComp<IconComponent>(out var targetIcon, em.ComponentFactory))
            {
                Assert.That(disguise.RsiState.ToString(), Is.EqualTo(targetIcon.Icon.RsiState));
                Assert.That(disguise.Texture, Is.Null);
            }
            else if (sprites.GetPrototypeIcon(client.ProtoMan.Index<EntityPrototype>(prototype)) is RSI.State expectedState)
            {
                Assert.That(disguise.Rsi ?? sprite.BaseRSI, Is.SameAs(expectedState.RSI));
                Assert.That(disguise.RsiState, Is.EqualTo(expectedState.StateId));
                Assert.That(disguise.Texture, Is.Null);
            }
            else
                Assert.That(disguise.Texture, Is.SameAs(expected));

            // Повторное обновление не должно перезаписывать снимок уже скрытыми слоями.
            appearance.OnChangeData(uid, sprite);
            appearance.SetData(uid, DisguiseVisuals.Disguised, false);
            appearance.OnChangeData(uid, sprite);
            Assert.That(visible.All(layer => layer.Visible), Is.True);
            Assert.That(hidden.Visible, Is.False);
            Assert.That(disguise.Visible, Is.False);

            appearance.SetData(uid, DisguiseVisuals.Disguised, true);
            appearance.OnChangeData(uid, sprite);
            em.RemoveComponent<DisguisableComponent>(uid);
            Assert.That(visible.All(layer => layer.Visible), Is.True);
            Assert.That(hidden.Visible, Is.False);
            Assert.That(disguise.Visible, Is.False);
            em.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ArkVisualStatesUseConfiguredMappingsAndHideGatewayAfterReset()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitPost(() =>
        {
            var em = client.EntMan;
            var sprites = client.System<SpriteSystem>();
            var uid = em.SpawnEntity("SunriseArkOfClockworkJusticar", Robust.Shared.Map.MapCoordinates.Nullspace);
            var component = em.GetComponent<ArkOfClockworkJusticarComponent>(uid);
            var sprite = em.GetComponent<SpriteComponent>(uid);
            Assert.That(sprites.LayerMapTryGet((uid, sprite), "base", out var baseIndex, false), Is.True);
            Assert.That(sprites.LayerMapTryGet((uid, sprite), "gateway", out var gatewayIndex, false), Is.True);
            component.StageSpriteStates = ["summoning_stage_3", "summoning_stage_1", "summoning_stage_2"];
            component.ActiveGatewayState = "clockwork_gateway_disrupted";
            component.DisruptedGatewayState = "clockwork_gateway_active";

            void Refresh()
            {
                var changed = new AfterAutoHandleStateEvent(null!);
                client.System<HeartOfRatvarVisualizerSystem>().RaiseComponentEvent(uid, component, ref changed);
            }

            foreach (var stage in new[] { ClockworkArkStage.Invocation, ClockworkArkStage.Charging, ClockworkArkStage.Opening })
            {
                component.ActivationStage = stage;
                Refresh();
                Assert.That(sprites.LayerGetRsiState((uid, sprite), baseIndex).ToString(),
                    Is.EqualTo(component.StageSpriteStates[(int) stage - 1]));
                Assert.That(sprite[gatewayIndex].Visible, Is.False);
            }
            component.Breaching = true;
            Refresh();
            Assert.That(sprite[gatewayIndex].Visible, Is.True);
            Assert.That(sprites.LayerGetRsiState((uid, sprite), gatewayIndex).ToString(), Is.EqualTo(component.ActiveGatewayState));
            component.Breaching = false;
            component.Disrupting = true;
            Refresh();
            Assert.That(sprite[gatewayIndex].Visible, Is.True);
            Assert.That(sprites.LayerGetRsiState((uid, sprite), gatewayIndex).ToString(), Is.EqualTo(component.DisruptedGatewayState));
            component.Disrupting = false;
            Refresh();
            Assert.That(sprite[gatewayIndex].Visible, Is.False);
            Assert.That(sprite[gatewayIndex].Scale, Is.EqualTo(System.Numerics.Vector2.One));
            Assert.That(sprite[gatewayIndex].Color, Is.EqualTo(Robust.Shared.Maths.Color.White));
            em.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }
}
