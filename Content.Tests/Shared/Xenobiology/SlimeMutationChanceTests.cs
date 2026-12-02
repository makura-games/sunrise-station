using Content.Shared._Sunrise.Xenobiology.EntityEffects;
using Content.Shared.FixedPoint;
using NUnit.Framework;

namespace Content.Tests.Shared.Xenobiology;

[TestFixture]
public sealed class SlimeMutationChanceTests
{
    [TestCase(0f)]
    [TestCase(1f)]
    public void OpposingChangesCancelAtChanceBounds(float chance)
    {
        var changes = FixedPoint2.New(0.25f) + FixedPoint2.New(-0.25f);
        var (modifier, result) = SlimeMutationChance.CalculateAdjustment(
            FixedPoint2.Zero,
            FixedPoint2.New(chance),
            changes);

        Assert.That(modifier, Is.EqualTo(FixedPoint2.Zero));
        Assert.That(result, Is.EqualTo(FixedPoint2.New(chance)));
    }

    [TestCase(0.9f, 0.25f, 1f)]
    [TestCase(0.1f, -0.25f, 0f)]
    public void MutationChanceRemainsWithinZeroAndOne(float chance, float change, float expected)
    {
        var (_, result) = SlimeMutationChance.CalculateAdjustment(
            FixedPoint2.Zero,
            FixedPoint2.New(chance),
            FixedPoint2.New(change));

        Assert.That(result, Is.EqualTo(FixedPoint2.New(expected)));
    }

    [Test]
    public void CumulativeAdjustmentIsLimitedToTwentyFivePercentagePoints()
    {
        var (modifier, chance) = SlimeMutationChance.CalculateAdjustment(
            FixedPoint2.Zero,
            FixedPoint2.New(0.5f),
            FixedPoint2.New(0.5f));

        Assert.That(modifier, Is.EqualTo(FixedPoint2.New(0.25f)));
        Assert.That(chance, Is.EqualTo(FixedPoint2.New(0.75f)));

        (modifier, chance) = SlimeMutationChance.CalculateAdjustment(
            modifier,
            chance,
            FixedPoint2.New(0.5f));

        Assert.That(modifier, Is.EqualTo(FixedPoint2.New(0.25f)));
        Assert.That(chance, Is.EqualTo(FixedPoint2.New(0.75f)));

        (modifier, chance) = SlimeMutationChance.CalculateAdjustment(
            modifier,
            chance,
            FixedPoint2.New(-1f));

        Assert.That(modifier, Is.EqualTo(FixedPoint2.New(-0.25f)));
        Assert.That(chance, Is.EqualTo(FixedPoint2.New(0.25f)));
    }
}
