using System.Linq;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkMechVisualsTest
{
    [TestCase("PinionAirlock")]
    [TestCase("PinionAirlockGlass")]
    public async Task PinionInheritedLayersHaveValidRsiStates(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitPost(() =>
        {
            var uid = client.EntMan.SpawnEntity(prototype, MapCoordinates.Nullspace);
            var sprite = client.EntMan.GetComponent<SpriteComponent>(uid);
            Assert.That(sprite.AllLayers.Count(), Is.EqualTo(9));
            foreach (var layer in sprite.AllLayers)
            {
                var rsi = layer.Rsi ?? sprite.BaseRSI;
                Assert.That(rsi, Is.Not.Null);
                Assert.That(rsi!.TryGetState(layer.RsiState, out _), Is.True, layer.RsiState.ToString());
            }
            client.EntMan.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("MechPaddy")]
    [TestCase("MechVim")]
    [TestCase("MechHamtr")]
    public async Task UnmappedMechKeepsOwnStatesWithTintAndRestoresAfterDeconversion(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitPost(() =>
        {
            var em = client.EntMan;
            var sprites = client.System<SpriteSystem>();
            var appearance = client.System<AppearanceSystem>();
            var uid = em.SpawnEntity(prototype, MapCoordinates.Nullspace);
            var sprite = em.GetComponent<SpriteComponent>(uid);
            var mech = em.GetComponent<MechComponent>(uid);
            Assert.That(sprites.LayerMapTryGet((uid, sprite), MechVisualLayers.Base, out var baseIndex, false),
                Is.True);
            var originalColor = sprite[baseIndex].Color;
            var originalLayerCount = sprite.AllLayers.Count();
            em.AddComponent<ClockworkMechComponent>(uid);
            appearance.SetData(uid, MechVisuals.Open, false);
            appearance.SetData(uid, MechVisuals.Broken, false);
            appearance.OnChangeData(uid, sprite);
            Assert.That(sprite[baseIndex].Visible, Is.False);
            var body = sprite.AllLayers.Single(layer => layer.Visible);
            var cultColor = body.Color;
            Assert.That(cultColor, Is.Not.EqualTo(originalColor));
            Assert.That(body.RsiState.ToString(), Is.EqualTo(mech.BaseState));

            var settings = em.GetComponent<ClockworkMechAppearanceComponent>(uid);
            settings.FallbackTint = Robust.Shared.Maths.Color.Cyan;
            appearance.OnChangeData(uid, sprite);
            cultColor = originalColor * settings.FallbackTint;
            Assert.That(sprite.AllLayers.Single(layer => layer.Visible).Color, Is.EqualTo(cultColor));

            foreach (var broken in new[] { false, true, false })
            {
                appearance.SetData(uid, MechVisuals.Open, true);
                appearance.SetData(uid, MechVisuals.Broken, broken);
                appearance.OnChangeData(uid, sprite);
                appearance.OnChangeData(uid, sprite);
                body = sprite.AllLayers.Single(layer => layer.Visible);
                Assert.That(body.RsiState.ToString(), Is.EqualTo(broken ? mech.BrokenState : mech.OpenState));
                Assert.That(body.Color, Is.EqualTo(cultColor));
                Assert.That(sprite.AllLayers.Count(), Is.EqualTo(originalLayerCount + 1));
            }

            em.RemoveComponent<ClockworkMechComponent>(uid);
            Assert.That(sprite.AllLayers.Count(), Is.EqualTo(originalLayerCount));
            Assert.That(sprite[baseIndex].Visible, Is.True);
            Assert.That(sprite[baseIndex].Color, Is.EqualTo(originalColor));
            em.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("MechRipley", "ripley_ratvar")]
    [TestCase("MechPhazon", "phazon_ratvar")]
    public async Task MappedMechUsesCultSpritesAndLocalBrokenSprite(string prototype, string state)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitPost(() =>
        {
            var em = client.EntMan;
            var sprites = client.System<SpriteSystem>();
            var appearance = client.System<AppearanceSystem>();
            var uid = em.SpawnEntity(prototype, MapCoordinates.Nullspace);
            var sprite = em.GetComponent<SpriteComponent>(uid);
            Assert.That(sprites.LayerMapTryGet((uid, sprite), MechVisualLayers.Base, out var baseIndex, false),
                Is.True);
            var localRsi = sprites.LayerGetEffectiveRsi((uid, sprite), baseIndex);
            em.AddComponent<ClockworkMechComponent>(uid);
            appearance.SetData(uid, MechVisuals.Open, false);
            appearance.SetData(uid, MechVisuals.Broken, false);
            appearance.OnChangeData(uid, sprite);
            Assert.That(sprite.AllLayers.Single(layer => layer.Visible).RsiState.ToString(),
                Is.EqualTo(state));
            appearance.SetData(uid, MechVisuals.Open, true);
            appearance.OnChangeData(uid, sprite);
            Assert.That(sprite.AllLayers.Single(layer => layer.Visible).RsiState.ToString(),
                Is.EqualTo(state + "-open"));

            appearance.SetData(uid, MechVisuals.Broken, true);
            appearance.OnChangeData(uid, sprite);
            Assert.That(sprite[baseIndex].Visible, Is.True);
            Assert.That(sprite.AllLayers.Count(layer => layer.Visible), Is.EqualTo(1));
            Assert.That(sprites.LayerGetEffectiveRsi((uid, sprite), baseIndex), Is.SameAs(localRsi));
            Assert.That(sprite[baseIndex].RsiState.ToString(),
                Is.EqualTo(em.GetComponent<MechComponent>(uid).BrokenState));

            appearance.SetData(uid, MechVisuals.Broken, false);
            appearance.OnChangeData(uid, sprite);
            Assert.That(sprite[baseIndex].Visible, Is.False);
            Assert.That(sprite.AllLayers.Single(layer => layer.Visible).RsiState.ToString(),
                Is.EqualTo(state + "-open"));
            em.RemoveComponent<ClockworkMechComponent>(uid);
            Assert.That(sprite[baseIndex].Visible, Is.True);
            em.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }
}
