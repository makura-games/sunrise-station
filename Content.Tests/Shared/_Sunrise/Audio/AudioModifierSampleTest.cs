using Content.Shared._Sunrise.Audio;
using NUnit.Framework;

namespace Content.Tests.Shared._Sunrise.Audio;

[TestFixture]
public sealed class AudioModifierSampleTest
{
    [Test]
    public void NormalizedClampsGainAndOcclusionAndHandlesNonFiniteValues()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new AudioModifierSample(1.5f, -2f).Normalized(),
                Is.EqualTo(new AudioModifierSample(1f, 0f)));
            Assert.That(new AudioModifierSample(-0.5f, 3.25f).Normalized(),
                Is.EqualTo(new AudioModifierSample(0f, 3.25f)));
            Assert.That(new AudioModifierSample(float.NaN, float.PositiveInfinity).Normalized(),
                Is.EqualTo(new AudioModifierSample(0f, 0f)));
            Assert.That(new AudioModifierSample(float.NegativeInfinity, float.NaN).Normalized(),
                Is.EqualTo(new AudioModifierSample(0f, 0f)));
        });
    }

    [Test]
    public void InfiniteGainIsNotIdentity()
    {
        Assert.That(new AudioModifierSample(float.PositiveInfinity).IsIdentity, Is.False);
    }

    [Test]
    public void CombineMultipliesGainAndAddsOcclusion()
    {
        var a = new AudioModifierSample(0.5f, 2f);
        var b = new AudioModifierSample(0.4f, 3.5f);

        var combined = a.Combine(b);

        Assert.Multiple(() =>
        {
            Assert.That(combined.Gain, Is.EqualTo(0.2f).Within(0.00001f));
            Assert.That(combined.Occlusion, Is.EqualTo(5.5f).Within(0.00001f));
            Assert.That(AudioModifierSample.Identity.Combine(a), Is.EqualTo(a));
            Assert.That(a.Combine(AudioModifierSample.Identity), Is.EqualTo(a));
        });
    }

    [Test]
    public void ParameterlessConstructorReturnsIdentity()
    {
        var sample = new AudioModifierSample();
        Assert.Multiple(() =>
        {
            Assert.That(sample, Is.EqualTo(AudioModifierSample.Identity));
            Assert.That(sample.Gain, Is.EqualTo(1f));
            Assert.That(sample.Occlusion, Is.Zero);
            Assert.That(sample.IsIdentity, Is.True);
        });
    }
}
