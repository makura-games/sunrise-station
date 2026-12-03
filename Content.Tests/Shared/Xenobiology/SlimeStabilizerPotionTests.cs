using Content.Shared._Sunrise.Xenobiology;
using Content.Shared._Sunrise.Xenobiology.Potions;
using Content.Shared.FixedPoint;
using NUnit.Framework;

namespace Content.Tests.Shared.Xenobiology;

[TestFixture]
public sealed class SlimeStabilizerPotionTests
{
    [TestCase(0f, 0.25f, false)]
    [TestCase(0.1f, -0.25f, false)]
    [TestCase(0.3f, -0.25f, true)]
    [TestCase(0.5f, 0.25f, true)]
    public void PotionIsOnlyConsumedWhenItLowersFinalChance(float baseChance, float modifier, bool expected)
    {
        var slime = new SlimeComponent
        {
            MutationChance = FixedPoint2.New(baseChance),
            SlimeMutationChanceModifier = FixedPoint2.New(modifier),
        };

        Assert.That(SlimeStabilizerPotionSystem.WouldReduceMutationChance(slime), Is.EqualTo(expected));
    }
}
