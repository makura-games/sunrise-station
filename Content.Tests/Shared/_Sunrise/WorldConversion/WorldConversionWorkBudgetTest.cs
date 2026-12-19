using Content.Shared._Sunrise.WorldConversion;
using NUnit.Framework;

namespace Content.Tests.Shared._Sunrise.WorldConversion;

[TestFixture]
public sealed class WorldConversionWorkBudgetTest
{
    /// <summary>
    /// Проверяет детерминированное ограничение шагов в бюджете конверсии мира.
    /// </summary>
    [Test]
    public void WorkBudgetHasDeterministicStepLimit()
    {
        var budget = new WorldConversionWorkBudget(4, double.PositiveInfinity);
        for (var i = 0; i < 4; i++)
            Assert.That(budget.TrySpend(), Is.True);

        Assert.That(budget.TrySpend(), Is.False);
        Assert.That(budget.SpentSteps, Is.EqualTo(4));
        Assert.That(new WorldConversionWorkBudget(4, 0).TrySpend(), Is.False);
    }
}
