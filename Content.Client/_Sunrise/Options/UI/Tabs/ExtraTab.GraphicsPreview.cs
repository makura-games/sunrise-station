using Content.Client._Sunrise.Shaders.PostProcess;
using Content.Client.Options.UI;
using Content.Shared._Sunrise.Light.ColorGrading;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Options.UI.Tabs;

public sealed partial class ExtraTab
{
    private static readonly ProtoId<ColorGradePrototype> PreviewGrade = "SunriseColorGradeAlertRed";

    private void AddGraphicsPreview(BoxContainer slot)
    {
        var scene = new SettingsWorldPreview(_entities, null);
        var preview = scene.Graphics!;
        var grade = ColorGradingSystem.Grade.From(_prototype.Index(PreviewGrade));
        var impact = new Button { Name = "PreviewImpact", Text = Loc.GetString("sunrise-settings-preview-impact") };
        impact.OnPressed += _ => preview.Post.PreviewImpact = ImpactEffectsStrengthSlider.Slider.Value;
        slot.GetChild(0).AddChild(impact);
        slot.AddChild(scene);
        _refreshPreview = () =>
        {
            impact.Disabled = !ImpactEffectsCheckBox.Pressed || ImpactEffectsStrengthSlider.Slider.Value <= 0f;
            if (impact.Disabled)
                preview.Post.PreviewImpact = 0f;
            UpdateGraphicsPreview(preview, grade);
        };
    }

    private void UpdateGraphicsPreview(GraphicsPreview preview, ColorGradingSystem.Grade grade)
    {
        // Пресет при сохранении имеет приоритет над отдельными правками.
        var preset = _graphicsPreset.IsModified()
            ? (GraphicsQualityLevel) GraphicsPresetDropDown.Button.SelectedId
            : GraphicsQualityLevel.Custom;
        bool Enabled(CVarDef<bool> cvar, CheckBox toggle) =>
            GraphicsQualityPresets.PreviewValue(cvar, preset, toggle.Pressed);
        static float Strength(bool enabled, OptionSlider slider) => enabled ? slider.Slider.Value : 0f;

        var post = preview.Post;
        var gi = preview.Gi;
        var tonemap = preview.Tonemap;
        preview.Steam.PreviewQuality = (ParticleQualityLevel) (DropDownParticleQuality.Button.SelectedMetadata as int? ?? 0);
        post.Bloom = Strength(Enabled(SunriseCCVars.LightBloomEnabled, LightBloomEnabledCheckBox), LightBloomStrengthSlider);
        post.BloomThreshold = LightBloomThresholdSlider.Slider.Value;
        post.BloomRadius = LightBloomRadiusSlider.Slider.Value;
        post.Brightness = ScreenBrightnessSlider.Slider.Value;
        tonemap.RollOff = LightTonemapCheckBox.Pressed;
        tonemap.Boost = LightBoostSlider.Slider.Value;
        tonemap.Exposure = _cfg.GetCVar(SunriseCCVars.LightTonemapExposure);
        tonemap.Knee = _cfg.GetCVar(SunriseCCVars.LightTonemapKnee);
        tonemap.MaxLight = _cfg.GetCVar(SunriseCCVars.LightTonemapMax);

        gi.Enabled = post.GiEnabled = Enabled(SunriseCCVars.GlobalIllumination, GlobalIlluminationCheckBox);
        gi.Rays = GraphicsQualityPresets.PreviewValue(SunriseCCVars.GlobalIlluminationRays, preset, (int) GiRaysSlider.Slider.Value);
        gi.Resolution = GraphicsQualityPresets.PreviewValue(SunriseCCVars.GlobalIlluminationResolution, preset,
            _cfg.GetCVar(SunriseCCVars.GlobalIlluminationResolution));
        gi.Starlight = post.GiStarlight = Enabled(SunriseCCVars.GlobalIlluminationStarlight, GiStarlightCheckBox);
        gi.SurfaceColor = post.GiSurfaceColor = Enabled(SunriseCCVars.GlobalIlluminationSurfaceColor, GiSurfaceColorCheckBox);
        post.GiEmission = Enabled(SunriseCCVars.GlobalIlluminationEmission, GiEmissionCheckBox);
        post.GiEmissionStrength = _cfg.GetCVar(SunriseCCVars.GlobalIlluminationEmissionStrength);
        post.GiEmissionThreshold = _cfg.GetCVar(SunriseCCVars.GlobalIlluminationEmissionThreshold);
        post.GiStarlightStrength = _cfg.GetCVar(SunriseCCVars.GlobalIlluminationStarlightStrength);
        gi.Temporal = _cfg.GetCVar(SunriseCCVars.GlobalIlluminationTemporal);
        gi.Distance = _cfg.GetCVar(SunriseCCVars.GlobalIlluminationDistance);
        gi.Strength = _cfg.GetCVar(SunriseCCVars.GlobalIlluminationStrength);
        gi.Blur = _cfg.GetCVar(SunriseCCVars.GlobalIlluminationBlur);
        gi.SurfaceTint = _cfg.GetCVar(SunriseCCVars.GlobalIlluminationSurfaceTint);
        gi.FloorBounce = _cfg.GetCVar(SunriseCCVars.GlobalIlluminationFloorBounce);

        post.Scotopic = Strength(Enabled(SunriseCCVars.ScotopicVision, ScotopicVisionCheckBox), ScotopicVisionStrengthSlider);
        post.Vignette = Strength(Enabled(SunriseCCVars.Vignette, VignetteCheckBox), VignetteStrengthSlider);
        post.Grain = Strength(Enabled(SunriseCCVars.FilmGrain, FilmGrainCheckBox), FilmGrainStrengthSlider);
        post.Dust = Strength(Enabled(SunriseCCVars.DustMotes, DustMotesCheckBox), DustMotesStrengthSlider);
        post.Haze = Strength(Enabled(SunriseCCVars.HeatHaze, HeatHazeCheckBox) && !_cfg.GetCVar(CCVars.DisableHeatDistortion), HeatHazeStrengthSlider);
        post.Gloss = Strength(Enabled(SunriseCCVars.FloorGloss, FloorGlossCheckBox), FloorGlossStrengthSlider);
        post.FloorReflections = GraphicsQualityPresets.PreviewValue(SunriseCCVars.FloorReflections, preset,
            _cfg.GetCVar(SunriseCCVars.FloorReflections));
        post.SoftFov = Strength(SoftFovCheckBox.Pressed, SoftFovStrengthSlider) * ScreenPostProcessOverlay.MaxSoftFov;
        post.PreviewGrade = ColorGradingSystem.Grade.Lerp(ColorGradingSystem.Grade.Identity, grade,
            Strength(ColorGradingCheckBox.Pressed, ColorGradingStrengthSlider));
    }
}
