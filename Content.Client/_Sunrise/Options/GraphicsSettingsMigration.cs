using Content.Client._Sunrise.Options.UI;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Options;

internal static class GraphicsSettingsMigration
{
    // Увеличиваем только для повторного сброса у всех игроков. Начальное значение CVar остаётся нулевым.
    internal const int CurrentVersion = 1;

    public static bool TryApply(IConfigurationManager cfg)
    {
        if (cfg.GetCVar(SunriseCCVars.GraphicsSettingsVersion) >= CurrentVersion)
            return false;

        foreach (var setting in GraphicsQualityPresets.Settings)
            Reset(setting);

        // Эти настройки сохраняются отдельно от пресетов качества.
        Reset(SunriseCCVars.GlobalIlluminationTemporal);
        Reset(SunriseCCVars.GlobalIlluminationBlur);
        Reset(SunriseCCVars.LightBloomStrength);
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

        cfg.SetCVar(SunriseCCVars.GraphicsSettingsVersion, CurrentVersion);
        return true;

        void Reset(CVarDef setting)
        {
            if (!Equals(cfg.GetCVar(setting.Name), setting.DefaultValue))
                cfg.SetCVar(setting.Name, setting.DefaultValue);
        }
    }
}
