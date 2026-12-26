using System.IO;
using Content.Client._Sunrise.Options;
using Content.Client._Sunrise.Options.UI;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Moq;
using NUnit.Framework;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Timing;
using Robust.UnitTesting;

namespace Content.Tests.Client._Sunrise.Options;

[TestFixture, TestOf(typeof(GraphicsSettingsMigration))]
public sealed class GraphicsSettingsMigrationTest
{
    private static IConfigurationManager CreateConfig()
    {
        return MockInterfaces.MakeConfigurationManager(
            new Mock<IGameTiming>().Object,
            new LogManager(),
            isServer: false,
            loadCvarsFromTypes: [typeof(CVars), typeof(CCVars), typeof(SunriseCCVars)]);
    }

    [Test]
    public void ResetsNewEffects()
    {
        var cfg = CreateConfig();
        cfg.SetCVar(SunriseCCVars.FloorReflections, true);
        cfg.SetCVar(SunriseCCVars.GlobalIlluminationEmission, false);
        cfg.SetCVar(SunriseCCVars.GlobalIlluminationTemporal, false);
        cfg.SetCVar(SunriseCCVars.SoftFov, false);
        cfg.SetCVar(SunriseCCVars.SoftFovStrength, 0.9f);
        cfg.SetCVar(SunriseCCVars.ScreenBrightness, 1.4f);

        Assert.That(GraphicsSettingsMigration.TryApply(cfg), Is.True);
        Assert.That(cfg.GetCVar(SunriseCCVars.GraphicsSettingsVersion), Is.EqualTo(GraphicsSettingsMigration.CurrentVersion));
        Assert.That(GraphicsQualityPresets.FindLevel(cfg), Is.EqualTo(GraphicsQualityLevel.High));
        Assert.That(cfg.GetCVar(SunriseCCVars.GlobalIlluminationTemporal), Is.True);
        Assert.That(cfg.GetCVar(SunriseCCVars.SoftFov), Is.True);
        Assert.That(cfg.GetCVar(SunriseCCVars.SoftFovStrength), Is.EqualTo(SunriseCCVars.SoftFovStrength.DefaultValue));
        Assert.That(cfg.GetCVar(SunriseCCVars.ScreenBrightness), Is.EqualTo(SunriseCCVars.ScreenBrightness.DefaultValue));
    }

    [Test]
    public void KeepsOldSettings()
    {
        var cfg = CreateConfig();
        cfg.SetCVar(CVars.LightResolutionScale, 1f);
        cfg.SetCVar(CCVars.AmbientOcclusionResolutionScale, 0.75f);
        cfg.SetCVar(SunriseCCVars.LightBloomEnabled, false);
        cfg.SetCVar(SunriseCCVars.LightBloomStrength, 1.5f);

        Assert.That(GraphicsSettingsMigration.TryApply(cfg), Is.True);
        Assert.That(cfg.GetCVar(CVars.LightResolutionScale), Is.EqualTo(1f));
        Assert.That(cfg.GetCVar(CCVars.AmbientOcclusionResolutionScale), Is.EqualTo(0.75f));
        Assert.That(cfg.GetCVar(SunriseCCVars.LightBloomEnabled), Is.False);
        Assert.That(cfg.GetCVar(SunriseCCVars.LightBloomStrength), Is.EqualTo(1.5f));
        Assert.That(cfg.GetCVar(SunriseCCVars.GlobalIllumination), Is.True);
        Assert.That(cfg.GetCVar(SunriseCCVars.FloorGloss), Is.True);
    }

    [TestCase("light.resolution_scale", 0.125f)]
    [TestCase("light.soft_shadows", false)]
    [TestCase("light.blur", false)]
    [TestCase("light.ambient_occlusion", false)]
    [TestCase("light.ambient_occlusion_resolution_scale", 0.25f)]
    [TestCase("parallax.low_quality", true)]
    public void SetsLowEffectsForLoweredSettings(string name, object value)
    {
        var cfg = CreateConfig();
        cfg.SetCVar(name, value);

        Assert.That(GraphicsSettingsMigration.TryApply(cfg), Is.True);
        Assert.That(cfg.GetCVar(name), Is.EqualTo(value));
        Assert.That(cfg.GetCVar(SunriseCCVars.LightBloomEnabled), Is.True);
        Assert.That(cfg.GetCVar(SunriseCCVars.GlobalIllumination), Is.False);
        Assert.That(cfg.GetCVar(SunriseCCVars.FloorGloss), Is.False);
        Assert.That(cfg.GetCVar(SunriseCCVars.HeatHaze), Is.False);
    }

    [Test]
    public void KeepsDisplayAudioAndDebugSettings()
    {
        var cfg = CreateConfig();
        cfg.SetCVar(CVars.DisplayCompat, true);
        cfg.SetCVar(CVars.DisplayMaxFPS, 120);
        cfg.SetCVar(CVars.DisplayVSync, false);
        cfg.SetCVar(CVars.DisplayWidth, 1600);
        cfg.SetCVar(CVars.DisplayWindowMode, 1);
        cfg.SetCVar(CVars.DisplayUIScale, 1.25f);
        cfg.SetCVar(CVars.AudioMasterVolume, 0.2f);
        cfg.SetCVar(SunriseCCVars.GlobalIlluminationDebug, 2);

        Assert.That(GraphicsSettingsMigration.TryApply(cfg), Is.True);
        Assert.That(cfg.GetCVar(CVars.DisplayCompat), Is.True);
        Assert.That(cfg.GetCVar(CVars.DisplayMaxFPS), Is.EqualTo(120));
        Assert.That(cfg.GetCVar(CVars.DisplayVSync), Is.False);
        Assert.That(cfg.GetCVar(CVars.DisplayWidth), Is.EqualTo(1600));
        Assert.That(cfg.GetCVar(CVars.DisplayWindowMode), Is.EqualTo(1));
        Assert.That(cfg.GetCVar(CVars.DisplayUIScale), Is.EqualTo(1.25f));
        Assert.That(cfg.GetCVar(CVars.AudioMasterVolume), Is.EqualTo(0.2f));
        Assert.That(cfg.GetCVar(SunriseCCVars.GlobalIlluminationDebug), Is.EqualTo(2));
    }

    [Test]
    public void KeepsUserChangesAfterRestart()
    {
        var cfg = CreateConfig();
        Assert.That(GraphicsSettingsMigration.TryApply(cfg), Is.True);
        cfg.SetCVar(SunriseCCVars.GlobalIllumination, false);
        cfg.SetCVar(SunriseCCVars.ScreenBrightness, 0.8f);

        using var data = new MemoryStream();
        cfg.SaveToTomlStream(data, [
            SunriseCCVars.GraphicsSettingsVersion.Name,
            SunriseCCVars.GlobalIllumination.Name,
            SunriseCCVars.ScreenBrightness.Name,
        ]);
        var restarted = CreateConfig();
        data.Position = 0;
        restarted.LoadFromTomlStream(data);

        Assert.That(GraphicsSettingsMigration.TryApply(restarted), Is.False);
        Assert.That(restarted.GetCVar(SunriseCCVars.GlobalIllumination), Is.False);
        Assert.That(restarted.GetCVar(SunriseCCVars.ScreenBrightness), Is.EqualTo(0.8f));
    }

    [Test]
    public void SkipsNewerVersion()
    {
        var cfg = CreateConfig();
        const int newer = GraphicsSettingsMigration.CurrentVersion + 1;
        cfg.SetCVar(SunriseCCVars.GraphicsSettingsVersion, newer);
        GraphicsQualityPresets.Apply(cfg, GraphicsQualityLevel.Low);

        Assert.That(GraphicsSettingsMigration.TryApply(cfg), Is.False);
        Assert.That(cfg.GetCVar(SunriseCCVars.GraphicsSettingsVersion), Is.EqualTo(newer));
        Assert.That(GraphicsQualityPresets.FindLevel(cfg), Is.EqualTo(GraphicsQualityLevel.Low));
    }
}
