using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>Запрашивать настройки игроков, сохранять снимки и публиковать статистику.</summary>
    public static readonly CVarDef<bool> SettingsTelemetryEnabled =
        CVarDef.Create("settings_telemetry.enabled", false, CVar.SERVERONLY | CVar.ARCHIVE);
}
