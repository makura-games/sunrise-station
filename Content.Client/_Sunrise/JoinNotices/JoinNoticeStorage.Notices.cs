using Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;
using Content.Shared._Sunrise.JoinNotices;

namespace Content.Client._Sunrise.JoinNotices;

internal static partial class JoinNoticeStorage
{
    /// <summary>
    /// Разбирает строку со списком ID (через запятую или точку с запятой), удаляя пустые значения и дубликаты.
    /// </summary>
    public static List<string> ParseIds(string raw)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(raw))
            return result;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var parts = raw.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            if (part.Length == 0 || !seen.Add(part))
                continue;

            result.Add(part);
        }

        return result;
    }

    /// <summary>
    /// Преобразует область показа прототипа в область показа очереди входных окон.
    /// </summary>
    public static JoinWindowScope ToQueueScope(JoinNoticeScope scope)
    {
        return scope switch
        {
            JoinNoticeScope.Lobby => JoinWindowScope.Lobby,
            JoinNoticeScope.Gameplay => JoinWindowScope.Gameplay,
            JoinNoticeScope.Any => JoinWindowScope.Any,
            _ => JoinWindowScope.Lobby,
        };
    }

    /// <summary>
    /// Вычисляет стабильный FNV-1a 64-bit хеш содержимого универсального уведомления.
    /// </summary>
    public static string ComputeHash(JoinNoticePrototype proto)
    {
        var hash = new JoinWindowHashBuilder();
        hash.AppendField(proto.ID);
        hash.AppendField(proto.Title);
        hash.AppendField(proto.Subtitle);
        hash.AppendField(proto.Message);
        hash.AppendField(proto.ActionText);
        hash.AppendField(proto.ActionUrl);
        return hash.ComputeHash();
    }
}
