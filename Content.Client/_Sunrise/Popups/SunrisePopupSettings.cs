using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Popups;

internal enum SunrisePopupTheme : byte
{
    DoAfter,
    Minimal,
}

/// <summary>
/// Снимок клиентских настроек. При рисовании строк не обращаемся к конфигурации.
/// </summary>
internal sealed class SunrisePopupSettings(IConfigurationManager config)
{
    public bool Enhanced { get; } = config.GetCVar(SunriseCCVars.EnhancedPopups);
    public SunrisePopupTheme Theme { get; } = config.GetCVar(SunriseCCVars.PopupTheme) switch
    {
        "minimal" => SunrisePopupTheme.Minimal,
        _ => SunrisePopupTheme.DoAfter,
    };

    public float TextScale { get; } = Read(config, SunriseCCVars.PopupScale, 0.75f, 1.5f);
    public float NumberScale { get; } = Read(config, SunriseCCVars.PopupNumberScale, 0.75f, 2f);
    public float Duration { get; } = Read(config, SunriseCCVars.PopupDuration, 0.5f, 2f);
    public float Opacity { get; } = Read(config, SunriseCCVars.DamagePopupsBackgroundOpacity, 0f, 1f);
    public bool Icons { get; } = config.GetCVar(SunriseCCVars.PopupIcons);
    public bool Animations { get; } = config.GetCVar(SunriseCCVars.PopupAnimations);
    public bool AvoidOverlap { get; } = config.GetCVar(SunriseCCVars.PopupAvoidOverlap);
    public bool Fractions { get; } = config.GetCVar(SunriseCCVars.PopupFractions);
    public bool Healing { get; } = config.GetCVar(SunriseCCVars.PopupHealing);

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
        if (old.Enhanced != Settings.Enhanced)
        {
            Clear();
            _overlay.Presenter.Clear();
            _popups.Presenter = Settings.Enhanced ? _overlay.Presenter : null;
            return;
        }

        foreach (var group in _groups)
        {
            group.Animate = Settings.Animations;
            if (old.Fractions == Settings.Fractions)
                continue;

            foreach (var row in group.Rows)
            {
                var amount = FormatAmount(row.Entry.Amount, row.Style.ShowPlusSign);
                row.Text = row.Label == null ? amount : row.Label + " " + amount;
            }
        }

        // Значки, точность и группировка меняют размеры даже при прежнем масштабе.
        _layoutScale = 0;
        UpdateLayoutScale(_overlay.NumberScale);
    }
}
