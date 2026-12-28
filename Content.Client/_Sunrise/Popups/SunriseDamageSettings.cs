using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Popups;

/// <summary>
/// Снимок клиентских настроек. При рисовании строк не обращаемся к конфигурации.
/// </summary>
internal sealed class SunriseDamageSettings(IConfigurationManager config)
{
    public bool EnhancedDamage { get; init; } = config.GetCVar(SunriseCCVars.EnhancedDamagePopups);
    public SunrisePopupTheme DamageTheme { get; init; } = config.GetCVar(SunriseCCVars.DamageTheme) == "minimal"
        ? SunrisePopupTheme.Minimal : SunrisePopupTheme.Pixel;
    public float DamageDuration { get; init; } = Read(config, SunriseCCVars.DamageDuration, 0.5f, 2f);
    public bool DamageAnimations { get; init; } = config.GetCVar(SunriseCCVars.DamageAnimations);
    public bool DamageAvoidOverlap { get; init; } = config.GetCVar(SunriseCCVars.DamageAvoidOverlap);
    public float DamageOpacity { get; init; } = Read(config, SunriseCCVars.DamagePopupsBackgroundOpacity, 0f, 1f);

    public float NumberScale { get; init; } = Read(config, SunriseCCVars.PopupNumberScale, 0.75f, 2f);
    public bool Icons { get; init; } = config.GetCVar(SunriseCCVars.PopupIcons);
    public bool Fractions { get; init; } = config.GetCVar(SunriseCCVars.PopupFractions);
    public bool Healing { get; init; } = config.GetCVar(SunriseCCVars.PopupHealing);

    private static float Read(IConfigurationManager config, CVarDef<float> option, float min, float max)
    {
        var value = config.GetCVar(option);
        return float.IsFinite(value) ? Math.Clamp(value, min, max) : option.DefaultValue;
    }
}

public sealed partial class SunriseFloatingPopupSystem
{
    internal SunriseDamageSettings Settings { get; private set; } = default!;

    private void InitializeSettings()
    {
        Settings = new SunriseDamageSettings(_config);
        Subs.CVar(_config, SunriseCCVars.EnhancedDamagePopups, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.DamageTheme, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.DamageDuration, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.DamageAnimations, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.DamageAvoidOverlap, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupNumberScale, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupIcons, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupFractions, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.PopupHealing, RefreshSettings);
        Subs.CVar(_config, SunriseCCVars.DamagePopupsBackgroundOpacity, RefreshSettings);
    }

    private void RefreshSettings<T>(T value)
    {
        var old = Settings;
        Settings = new SunriseDamageSettings(_config);
        if (old.EnhancedDamage != Settings.EnhancedDamage && !Settings.EnhancedDamage)
        {
            _groups.Clear();
            _stackOffsets.Clear();
            _olderGroups.Clear();
        }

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
        UpdateLayoutScale(NumberScale);
    }
}
