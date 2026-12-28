using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>
    /// Список ID активных прототипов <c>joinNotice</c> через запятую для показа игрокам при входе.
    /// </summary>
    public static readonly CVarDef<string> JoinNoticesIds =
        CVarDef.Create("join_notices.ids", "", CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Сохранённые клиентом просмотренные/скрытые входные уведомления в формате <c>id:hash</c> через запятую.
    /// </summary>
    public static readonly CVarDef<string> JoinNoticesSeen =
        CVarDef.Create("join_notices.seen", "", CVar.CLIENTONLY | CVar.ARCHIVE);
}
