using System.Collections.Generic;
using System.Linq;
using Content.Client._Sunrise.Parallax;
using Content.Client.Parallax;
using Content.Client.Parallax.Data;
using Content.Shared._Sunrise.Parallax;
using NUnit.Framework;
using ActiveSkyEffect = Content.Client._Sunrise.Parallax.SkyEffectSystem.ActiveSkyEffect;

namespace Content.Tests.Client._Sunrise.Parallax;

[TestFixture]
public sealed class ParallaxDrawOrderTest
{
    [Test]
    public void LayersKeepTheirSeedIndicesAndYamlOrderAtEqualDepth()
    {
        var layers = new List<ParallaxLayerPrepared>
        {
            Layer(0, 50), Layer(1, 30), Layer(3, 0), Layer(4, 30),
        };

        ParallaxDrawOrder.SortLayers(layers);

        Assert.That(layers.Select(layer => layer.SourceIndex), Is.EqualTo(new[] { 3, 1, 4, 0 }));
    }

    [Test]
    public void EffectsFollowMapLayersAtEqualDepthAndThenLaunchOrder()
    {
        var order = new ParallaxDrawOrder();
        var layers = new[] { Layer(0, 0), Layer(1, 30), Layer(2, 30), Layer(3, 50) };
        var effects = new[] { Effect(1, 60), Effect(2, 30), Effect(3, 20), Effect(4, 30), Effect(5, -1) };

        order.Update(layers, effects);

        Assert.That(order.Effects.Select(e => e.Id), Is.EqualTo(new[] { 5, 3, 2, 4, 1 }));
        Assert.That(order.Effects.Select(e => e.BeforeLayer), Is.EqualTo(new[] { 0, 1, 3, 3, 4 }));
        Assert.That(order.OverlayStart, Is.EqualTo(4));
    }

    [Test]
    public void RefreshesOnQualityChangeRestartAndDepthChangeButNotAnimation()
    {
        var order = new ParallaxDrawOrder();
        var high = new[] { Layer(0, 0), Layer(1, 50) };
        var low = new[] { Layer(0, 0) };
        var effects = new[] { Effect(1, 20), Effect(2, 70) };
        Assert.That(order.Update(high, effects), Is.True);
        Assert.That(order.OverlayStart, Is.EqualTo(1));

        effects[0] = effects[0] with { Elapsed = 3f, Weight = 0.5f };
        Assert.That(order.Update(high, effects), Is.False);
        Assert.That(order.Update(low, effects), Is.True);
        Assert.That(order.OverlayStart, Is.Zero);

        effects[0] = Effect(3, 20);
        Assert.That(order.Update(low, effects), Is.True);
        effects[0].Effect.DrawDepth = 80;
        Assert.That(order.Update(low, effects), Is.True);
        Assert.That(order.Effects[0].SourceIndex, Is.EqualTo(1));
        Assert.That(order.Update(low, []), Is.True);
        Assert.That(order.Effects, Is.Empty);
    }

    private static ParallaxLayerPrepared Layer(int index, int depth) => new()
    {
        SourceIndex = index,
        Config = new ParallaxLayerConfig { DrawDepth = depth },
    };

    private static ActiveSkyEffect Effect(int id, int depth) =>
        new(new SkyEffectPrototype { DrawDepth = depth }, 1f, 0f, 0f, id);
}
