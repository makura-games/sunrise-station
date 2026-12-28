using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Popups;

internal enum SunrisePopupTheme : byte
{
    Pixel,
    Minimal,
}

/// <summary>
/// Снимок клиентских настроек. При рисовании строк не обращаемся к конфигурации.
/// </summary>
internal sealed class SunrisePopupSettings(IConfigurationManager config)
{
    public bool EnhancedText { get; init; } = config.GetCVar(SunriseCCVars.EnhancedPopups);
    public bool EnhancedDamage { get; init; } = config.GetCVar(SunriseCCVars.EnhancedDamagePopups);
    public bool EnhancedEmotes { get; init; } = config.GetCVar(SunriseCCVars.EnhancedEmotePopups);
    public SunrisePopupTheme Theme { get; init; } = config.GetCVar(SunriseCCVars.PopupTheme) switch
    {
        "minimal" => SunrisePopupTheme.Minimal,
        _ => SunrisePopupTheme.Pixel,
    };

    public SunrisePopupTheme DamageTheme { get; init; } = config.GetCVar(SunriseCCVars.DamageTheme) == "minimal"
        ? SunrisePopupTheme.Minimal : SunrisePopupTheme.Pixel;
    public float DamageDuration { get; init; } = Read(config, SunriseCCVars.DamageDuration, 0.5f, 2f);
    public bool DamageAnimations { get; init; } = config.GetCVar(SunriseCCVars.DamageAnimations);
    public bool DamageAvoidOverlap { get; init; } = config.GetCVar(SunriseCCVars.DamageAvoidOverlap);
    public float DamageOpacity { get; init; } = Read(config, SunriseCCVars.DamagePopupsBackgroundOpacity, 0f, 1f);

    public float TextScale { get; init; } = Read(config, SunriseCCVars.PopupScale, 0.75f, 1.5f);
    public float NumberScale { get; init; } = Read(config, SunriseCCVars.PopupNumberScale, 0.75f, 2f);
    public float Duration { get; init; } = Read(config, SunriseCCVars.PopupDuration, 0.5f, 2f);
    public float Opacity { get; init; } = Read(config, SunriseCCVars.PopupTextOpacity, 0f, 1f);
    public bool Icons { get; init; } = config.GetCVar(SunriseCCVars.PopupIcons);
    public bool Animations { get; init; } = config.GetCVar(SunriseCCVars.PopupAnimations);
    public bool AvoidOverlap { get; init; } = config.GetCVar(SunriseCCVars.PopupAvoidOverlap);
    public bool Fractions { get; init; } = config.GetCVar(SunriseCCVars.PopupFractions);
    public bool Healing { get; init; } = config.GetCVar(SunriseCCVars.PopupHealing);

    // Сохраняем прежний общий вид при первом запуске после разделения настроек.
    internal static void SeparateStyles(IConfigurationManager config)
    {
        if (config.GetCVar(SunriseCCVars.PopupStylesSeparated))
            return;

        config.SetCVar(SunriseCCVars.DamageTheme, config.GetCVar(SunriseCCVars.PopupTheme));
        config.SetCVar(SunriseCCVars.DamageDuration, config.GetCVar(SunriseCCVars.PopupDuration));
        config.SetCVar(SunriseCCVars.DamageAnimations, config.GetCVar(SunriseCCVars.PopupAnimations));
        config.SetCVar(SunriseCCVars.DamageAvoidOverlap, config.GetCVar(SunriseCCVars.PopupAvoidOverlap));
        config.SetCVar(SunriseCCVars.PopupTextOpacity, config.GetCVar(SunriseCCVars.DamagePopupsBackgroundOpacity));
        config.SetCVar(SunriseCCVars.PopupStylesSeparated, true);
    }

    private static float Read(IConfigurationManager config, CVarDef<float> option, float min, float max)
    {
        var value = config.GetCVar(option);
        return float.IsFinite(value) ? Math.Clamp(value, min, max) : option.DefaultValue;
    }
}

public sealed partial class SunriseFloatingPopupSystem
{
    internal SunrisePopupSettings Settings { get; private set; } = default!;

    private void InitializeSettings()
    {
        Settings = new SunrisePopupSettings(_config);
        Subs.CVar(_config, SunriseCCVars.EnhancedPopups, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.EnhancedDamagePopups, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.EnhancedEmotePopups, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.DamageTheme, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.DamageDuration, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.DamageAnimations, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.DamageAvoidOverlap, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupTextOpacity, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupTheme, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupScale, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupNumberScale, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupDuration, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupIcons, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupAnimations, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupAvoidOverlap, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupFractions, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupHealing, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.DamagePopupsBackgroundOpacity, RefreshSettings);
    }

    private void RefreshSettings<T>(T value)
    {
        var old = Settings;
        Settings = new SunrisePopupSettings(_config);
        if (old.EnhancedText != Settings.EnhancedText)
        {
            _overlay.Presenter.Clear();
            _popups.Presenter = Settings.EnhancedText ? _overlay.Presenter : null;
        }

        if (old.EnhancedDamage != Settings.EnhancedDamage && !Settings.EnhancedDamage)
        {
            _groups.Clear();
            _stackOffsets.Clear();
            _olderGroups.Clear();
        }

        if (old.EnhancedEmotes != Settings.EnhancedEmotes && !Settings.EnhancedEmotes)
            _actions.Clear();

        foreach (var group in _groups)
        {
            group.Animate = Settings.DamageAnimations;
            if (old.Fractions == Settings.Fractions)
                continue;

            foreach (var row in group.Rows)
            {
                var amount = FormatAmount(row.Entry.Amount, row.Style.ShowPlusSign, Settings.Fractions);
                row.Text = row.Label == null ? amount : row.Label + " " + amount;
            }
        }

        // Значки, точность и группировка меняют размеры даже при прежнем масштабе.
        _layoutScale = 0;
        UpdateLayoutScale(_overlay.NumberScale);
    }
}
