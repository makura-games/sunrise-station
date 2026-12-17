using System;
using Content.Shared._Sunrise.ClockworkCult;
using NUnit.Framework;

namespace Content.Tests.Server._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkHolyWaterTest
{
    [TestCase(0.05f, 60)]
    [TestCase(0.33f, 150)]
    public void HolyWaterChanceUsesElapsedTime(float chance, int threshold)
    {
        var start = TimeSpan.FromSeconds(threshold);
        float Chance(float from, float to)
            => ClockworkDeconvertCultistEntityEffectSystem.ChanceSince(chance, start, from, to);

        Assert.That(Chance(threshold - 2, threshold - 1), Is.Zero);
        Assert.That(Chance(threshold - 1, threshold), Is.EqualTo(chance).Within(0.00001f));
        Assert.That(Chance(threshold, threshold), Is.Zero);
        var oneSecond = Chance(threshold, threshold + 1);
        Assert.That(1 - (1 - oneSecond) * (1 - oneSecond), Is.EqualTo(chance).Within(0.00001f));
        Assert.That(Chance(threshold, threshold + 2), Is.EqualTo(chance).Within(0.00001f));
    }
}
