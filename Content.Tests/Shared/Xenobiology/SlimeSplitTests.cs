using Content.Server._Sunrise.NPC.HTN.PrimitiveTasks.Operators.Xenobiology;
using Content.Shared._Sunrise.Xenobiology;
using NUnit.Framework;

namespace Content.Tests.Shared.Xenobiology;

[TestFixture]
public sealed class SlimeSplitTests
{
    [TestCase(99.9f, false)]
    [TestCase(100f, true)]
    public void CanSplitOnlyAtFullNutrition(float nutrition, bool expected)
    {
        var slime = new SlimeComponent
        {
            CurrentNutrition = nutrition,
            MaxNutrition = 100f,
        };

        Assert.That(SlimeSplitOperator.IsReadyToSplit(slime), Is.EqualTo(expected));
    }
}
