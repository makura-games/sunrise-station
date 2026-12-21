using Content.Client._Sunrise.Research;
using Content.Shared._Sunrise.Research;
using Content.Shared.Power;
using NUnit.Framework;

namespace Content.Tests.Client._Sunrise.Research;

[TestFixture]
public sealed class PirateResearchDataSiphonUiTest
{
    [Test]
    public void AdapterMapsPowerStateWithoutChangingPirateTimers()
    {
        var state = new PirateResearchDataSiphonBuiState(
            true,
            128,
            PowerChargePowerStatus.Discharging,
            1200,
            2500,
            150,
            42,
            17,
            PirateResearchDataSiphonStatus.Active);

        var powerState = PirateResearchDataSiphonBoundUserInterface.ToPowerChargeState(state);

        Assert.Multiple(() =>
        {
            Assert.That(powerState.On, Is.True);
            Assert.That(powerState.Charge, Is.EqualTo(128));
            Assert.That(powerState.PowerStatus, Is.EqualTo(PowerChargePowerStatus.Discharging));
            Assert.That(powerState.PowerDraw, Is.EqualTo(1200));
            Assert.That(powerState.PowerDrawMax, Is.EqualTo(2500));
            Assert.That(powerState.EtaSeconds, Is.EqualTo(150));
            Assert.That(state.CycleEtaSeconds, Is.EqualTo(42));
            Assert.That(state.CooldownEtaSeconds, Is.EqualTo(17));
        });
    }
}
