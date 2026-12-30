using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>
    /// Собирать настройки игроков, сохранять снимки и публиковать статистику.
    /// </summary>
    public static readonly CVarDef<bool> SettingsTelemetryEnabled =
        CVarDef.Create("settings_telemetry.enabled", false, CVar.SERVER | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>
    /// Через сколько дней после последнего снимка удалять настройки игрока. Срок показывается игроку в уведомлении.
    /// Значение меньше 30 исказит срез игроков, активных за 30 дней.
    /// </summary>
    public static readonly CVarDef<int> SettingsTelemetryRetentionDays =
        CVarDef.Create("settings_telemetry.retention_days", 90, CVar.SERVER | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>
    /// Игрок закрыл уведомление о сборе настроек. До этого клиент ничего не отправляет.
    /// </summary>
    public static readonly CVarDef<bool> SettingsTelemetryNoticeSeen =
        CVarDef.Create("settings_telemetry.notice_seen", false, CVar.CLIENTONLY | CVar.ARCHIVE);
}
