using System.Linq;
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
