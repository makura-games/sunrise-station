using Content.Server._Sunrise.DamageOverlay;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using NUnit.Framework;

namespace Content.Tests._Sunrise.DamageOverlay;

[TestFixture]
public sealed class DamagePopupTests
{
    [Test]
    public void IndirectDamageHidesOnlyPositivePoisonAndRadiation()
    {
        var damage = new DamageSpecifier
        {
            DamageDict = { ["Poison"] = 3, ["Radiation"] = 4, ["Blunt"] = 9, ["Slash"] = -2 },
        };

        var visible = SunriseDamagePopupSystem.FilterIndirectDamage(damage);
        Assert.That(visible.DamageDict.Count, Is.EqualTo(2));
        Assert.That(visible.DamageDict["Blunt"], Is.EqualTo(FixedPoint2.New(9)));
        Assert.That(visible.DamageDict["Slash"], Is.EqualTo(FixedPoint2.New(-2)));
        Assert.That(visible.GetTotal(), Is.EqualTo(FixedPoint2.New(7)));
        Assert.That(damage.GetTotal(), Is.EqualTo(FixedPoint2.New(14)));
    }

    [TestCase("Poison")]
    [TestCase("Radiation")]
    public void HiddenDamageDoesNotCreatePopupButHealingRemains(string type)
    {
        var damage = new DamageSpecifier { DamageDict = { [type] = 3 } };
        Assert.That(SunriseDamagePopupSystem.FilterIndirectDamage(damage).DamageDict, Is.Empty);

        damage.DamageDict[type] = -3;
        Assert.That(SunriseDamagePopupSystem.FilterIndirectDamage(damage), Is.SameAs(damage));
    }
}
