using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Popups;

/// <summary>
/// Снимок клиентских настроек. При рисовании строк не обращаемся к конфигурации.
/// </summary>
internal sealed class SunrisePopupSettings(IConfigurationManager config)
{
    public bool EnhancedText { get; init; } = config.GetCVar(SunriseCCVars.EnhancedPopups);
    public bool EnhancedEmotes { get; init; } = config.GetCVar(SunriseCCVars.EnhancedEmotePopups);
    public SunrisePopupTheme Theme { get; init; } = config.GetCVar(SunriseCCVars.PopupTheme) switch
    {
        "minimal" => SunrisePopupTheme.Minimal,
        _ => SunrisePopupTheme.Pixel,
    };

    public float TextScale { get; init; } = Read(config, SunriseCCVars.PopupScale, 0.75f, 1.5f);
    public float Duration { get; init; } = Read(config, SunriseCCVars.PopupDuration, 0.5f, 2f);
    public float Opacity { get; init; } = Read(config, SunriseCCVars.PopupTextOpacity, 0f, 1f);
    public bool Animations { get; init; } = config.GetCVar(SunriseCCVars.PopupAnimations);
    public bool AvoidOverlap { get; init; } = config.GetCVar(SunriseCCVars.PopupAvoidOverlap);

    private static float Read(IConfigurationManager config, CVarDef<float> option, float min, float max)
    {
        var value = config.GetCVar(option);
        return float.IsFinite(value) ? Math.Clamp(value, min, max) : option.DefaultValue;
    }
}

public sealed partial class SunriseActionPopupSystem
{
    internal SunrisePopupSettings Settings { get; private set; } = default!;

    private void InitializeSettings()
    {
        Settings = new SunrisePopupSettings(_config);
        Subs.CVar(_config, SunriseCCVars.EnhancedPopups, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.EnhancedEmotePopups, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupTextOpacity, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupTheme, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupScale, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupDuration, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupAnimations, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupAvoidOverlap, RefreshSettings);
    }

    private void RefreshSettings<T>(T value)
    {
        var old = Settings;
        Settings = new SunrisePopupSettings(_config);
        if (old.EnhancedText != Settings.EnhancedText)
        {
            _popups.Presenter = Settings.EnhancedText ? _presenter : null;
        }

        if (old.EnhancedEmotes != Settings.EnhancedEmotes && !Settings.EnhancedEmotes)
            _actions.Clear();
    }
}
