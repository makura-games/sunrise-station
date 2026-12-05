using Content.Shared._Sunrise.Xenobiology;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using NUnit.Framework;

namespace Content.Tests.Shared.Xenobiology;

[TestFixture]
public sealed class SlimeProcessorTests
{
    [Test]
    public void IsSlimeCorpse_RequiresSlimeAndDeadMob()
    {
        var slime = new SlimeComponent();
        Assert.That(SlimeProcessorSystem.IsSlimeCorpse(slime, MobState.Dead), Is.True);
        Assert.That(SlimeProcessorSystem.IsSlimeCorpse(slime, MobState.Alive), Is.False);
        Assert.That(SlimeProcessorSystem.IsSlimeCorpse(null, MobState.Dead), Is.False);
    }
}
