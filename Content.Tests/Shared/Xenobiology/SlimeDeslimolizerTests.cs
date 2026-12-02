using Content.Shared._Sunrise.Xenobiology.EntityEffects;
using Content.Shared.FixedPoint;
using NUnit.Framework;

namespace Content.Tests.Shared.Xenobiology;

[TestFixture]
public sealed class SlimeDeslimolizerTests
{
    [Test]
    public void DoseAppliesConfiguredBonusUpToConfiguredMaximum()
    {
        var firstDose = SlimeDeslimolizer.CalculateBonus(
            FixedPoint2.Zero,
            FixedPoint2.New(0.5f),
            FixedPoint2.New(0.4f),
            FixedPoint2.New(0.5f));

        Assert.That(firstDose, Is.EqualTo(FixedPoint2.New(0.2f)));

        var cappedDose = SlimeDeslimolizer.CalculateBonus(
            FixedPoint2.New(0.2f),
            FixedPoint2.New(1f),
            FixedPoint2.New(0.4f),
            FixedPoint2.New(0.5f));

        Assert.That(cappedDose, Is.EqualTo(FixedPoint2.New(0.3f)));
    }
}
