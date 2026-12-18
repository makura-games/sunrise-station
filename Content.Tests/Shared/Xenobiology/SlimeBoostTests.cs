using Content.Shared._Sunrise.Xenobiology;
using NUnit.Framework;

namespace Content.Tests.Shared.Xenobiology;

[TestFixture]
public sealed class SlimeBoostTests
{
    [TestCase(3, null, 3)]
    [TestCase(3, 5, 5)]
    public void SplitAmountUsesOverrideWhenPresent(int baseSplitAmount, int? splitAmountOverride, int expected)
    {
        Assert.That(SlimeSystem.GetSplitAmount(baseSplitAmount, splitAmountOverride), Is.EqualTo(expected));
    }
}
