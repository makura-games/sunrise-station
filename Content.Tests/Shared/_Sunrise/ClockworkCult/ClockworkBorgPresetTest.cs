using System.Linq;
using Content.Server._Sunrise.ClockworkCult.Silicons;
using Content.Shared._Sunrise.ClockworkCult.Components;
using NUnit.Framework;

namespace Content.Tests.Shared._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkBorgPresetTest
{
    /// <summary>
    /// Проверяет, что пресеты боргов возвращают независимые списки модулей без мутации исходного.
    /// </summary>
    [Test]
    public void BorgPresetsHaveIndependentModuleLists()
    {
        var first = ClockworkBorgPreset.Default;
        var second = ClockworkBorgPreset.Default;
        var expectedModules = second.Modules.ToArray();
        first.Modules.Clear();
        Assert.That(second.Modules, Is.EqualTo(expectedModules));
        Assert.That(ClockworkBorgPreset.Default.Modules, Is.EqualTo(expectedModules));

        var upgrade = new ClockworkBorgUpgradeComponent();
        var otherUpgrade = new ClockworkBorgUpgradeComponent();
        upgrade.Preset.Modules.Clear();
        Assert.That(otherUpgrade.Preset.Modules, Is.EqualTo(expectedModules));
        Assert.That(ClockworkBorgPreset.Default.Modules, Is.EqualTo(expectedModules));

        var vessel = new ClockworkSoulVesselComponent();
        var vesselPreset = ClockworkBorgUpgradeSystem.CreateVesselPreset(vessel);
        vesselPreset.Modules.Clear();
        Assert.That(vessel.BorgModules, Is.EqualTo(expectedModules));
        Assert.That(ClockworkBorgUpgradeSystem.CreateVesselPreset(vessel).Modules, Is.EqualTo(expectedModules));
    }
}
