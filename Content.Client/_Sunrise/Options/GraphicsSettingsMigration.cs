using Content.Client._Sunrise.Options.UI;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Options;

internal static class GraphicsSettingsMigration
{
    // Увеличиваем только для повторного сброса у всех игроков. Начальное значение CVar остаётся нулевым.
    internal const int CurrentVersion = 1;

    // Эти настройки появились раньше пресетов, поэтому выбор игрока в них сохраняем.
    private static readonly HashSet<string> OldSettings =
    [
        CVars.LightResolutionScale.Name,
        CVars.LightSoftShadows.Name,
        CVars.LightBlur.Name,
        CCVars.AmbientOcclusion.Name,
        CCVars.AmbientOcclusionResolutionScale.Name,
        CCVars.ParallaxLowQuality.Name,
        SunriseCCVars.LightBloomEnabled.Name,
    ];

    public static bool TryApply(IConfigurationManager cfg)
    {
        if (cfg.GetCVar(SunriseCCVars.GraphicsSettingsVersion) >= CurrentVersion)
            return false;

        foreach (var setting in GraphicsQualityPresets.Settings)
        {
            if (!OldSettings.Contains(setting.Name))
                Reset(setting);
        }

        // Эти настройки сохраняются отдельно от пресетов качества.
        Reset(SunriseCCVars.GlobalIlluminationTemporal);
        Reset(SunriseCCVars.GlobalIlluminationBlur);
        Reset(SunriseCCVars.LightBloomThreshold);
        Reset(SunriseCCVars.LightBloomRadius);
        Reset(SunriseCCVars.LightTonemap);
        Reset(SunriseCCVars.LightBoost);
        Reset(SunriseCCVars.ScreenBrightness);
        Reset(SunriseCCVars.ScotopicVisionStrength);
        Reset(SunriseCCVars.VignetteStrength);
        Reset(SunriseCCVars.FilmGrainStrength);
        Reset(SunriseCCVars.DustMotesStrength);
        Reset(SunriseCCVars.HeatHazeStrength);
        Reset(SunriseCCVars.FloorGlossStrength);
        Reset(SunriseCCVars.SoftFov);
        Reset(SunriseCCVars.SoftFovStrength);
        Reset(SunriseCCVars.ImpactEffects);
        Reset(SunriseCCVars.ImpactEffectsStrength);
        Reset(SunriseCCVars.ColorGrading);
        Reset(SunriseCCVars.ColorGradingStrength);

        // Кто занижал старые настройки, тому дорогие новые эффекты включать нельзя.
        if (HasLoweredSettings(cfg))
            GraphicsQualityPresets.Apply(cfg, GraphicsQualityLevel.Low, except: OldSettings);

        cfg.SetCVar(SunriseCCVars.GraphicsSettingsVersion, CurrentVersion);
        return true;

        void Reset(CVarDef setting)
        {
            if (!Equals(cfg.GetCVar(setting.Name), setting.DefaultValue))
                cfg.SetCVar(setting.Name, setting.DefaultValue);
        }
    }

    private static bool HasLoweredSettings(IConfigurationManager cfg)
    {
        return cfg.GetCVar(CVars.LightResolutionScale) < CVars.LightResolutionScale.DefaultValue
               || !cfg.GetCVar(CVars.LightSoftShadows)
               || !cfg.GetCVar(CVars.LightBlur)
               || !cfg.GetCVar(CCVars.AmbientOcclusion)
               || cfg.GetCVar(CCVars.AmbientOcclusionResolutionScale) < CCVars.AmbientOcclusionResolutionScale.DefaultValue
               || cfg.GetCVar(CCVars.ParallaxLowQuality);
    }
}
