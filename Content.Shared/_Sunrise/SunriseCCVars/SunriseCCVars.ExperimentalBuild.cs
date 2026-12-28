using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>
    /// ID активного прототипа <c>experimentalBuildNotice</c> (пустая строка — окно отключено).
    /// </summary>
    public static readonly CVarDef<string> ExperimentalBuildNoticeId =
        CVarDef.Create("experimental_build.notice_id", "", CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Хеш последнего просмотренного уведомления об экспериментальном билде.
    /// </summary>
    public static readonly CVarDef<string> ExperimentalBuildLastSeenHash =
        CVarDef.Create("experimental_build.last_seen_hash", "", CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<string> ExperimentalBuildReadFeatures =
        CVarDef.Create("experimental_build.read_features", "", CVar.CLIENTONLY | CVar.ARCHIVE);
}
