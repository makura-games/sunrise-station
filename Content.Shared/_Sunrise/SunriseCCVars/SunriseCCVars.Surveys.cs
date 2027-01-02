using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    private const CVar SurveyServerFlags = CVar.SERVERONLY | CVar.ARCHIVE;

    public static readonly CVarDef<bool> SurveysEnabled =
        CVarDef.Create("surveys.enabled", false, CVar.SERVER | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>Корень сервиса опросов, например http://localhost:8000. Допускается суффикс /api/v1/.</summary>
    public static readonly CVarDef<string> SurveysApiUrl =
        CVarDef.Create("surveys.api_url", "", SurveyServerFlags);

    public static readonly CVarDef<string> SurveysApiToken =
        CVarDef.Create("surveys.api_token", "", CVar.SERVERONLY | CVar.CONFIDENTIAL);

    /// <summary>Пустая строка означает использование server.id.</summary>
    public static readonly CVarDef<string> SurveysServerId =
        CVarDef.Create("surveys.server_id", "", SurveyServerFlags);

    public static readonly CVarDef<int> SurveysRefreshInterval =
        CVarDef.Create("surveys.refresh_interval", 60, SurveyServerFlags);

    public static readonly CVarDef<int> SurveysApiTimeout =
        CVarDef.Create("surveys.api_timeout", 5, SurveyServerFlags);

    public static readonly CVarDef<int> SurveysCacheMaxAge =
        CVarDef.Create("surveys.cache_max_age", 300, SurveyServerFlags);

    public static readonly CVarDef<bool> SurveysAutoOpen =
        CVarDef.Create("surveys.auto_open", true, SurveyServerFlags);

    public static readonly CVarDef<bool> SurveysGhostReminder =
        CVarDef.Create("surveys.ghost_reminder", true, SurveyServerFlags);

    /// <summary>Предел одновременных запросов. Действует отдельно для загрузки и для действий игроков.</summary>
    public static readonly CVarDef<int> SurveysMaxParallelRequests =
        CVarDef.Create("surveys.max_parallel_requests", 4, SurveyServerFlags);
}
