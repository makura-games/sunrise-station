using System.Text;

namespace Content.Client._Sunrise.JoinNotices;

internal static partial class JoinNoticeStorage
{
    /// <summary>
    /// Разбирает клиентскую строку просмотренных уведомлений формата <c>id:hash,id2:hash2</c>.
    /// </summary>
    public static Dictionary<string, string> ParseSeenMap(string raw)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(raw))
            return result;

        var entries = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var entry in entries)
        {
            var sep = entry.IndexOf(':');
            if (sep <= 0 || sep >= entry.Length - 1)
                continue;

            var id = entry[..sep].Trim();
            var hash = entry[(sep + 1)..].Trim();
            if (id.Length > 0 && hash.Length > 0)
                result[id] = hash;
        }

        return result;
    }

    /// <summary>
    /// Сериализует карту просмотренных уведомлений обратно в строку формата <c>id:hash,...</c>.
    /// </summary>
    public static string SerializeSeenMap(IReadOnlyDictionary<string, string> map)
    {
        if (map.Count == 0)
            return string.Empty;

        var sb = new StringBuilder();
        var first = true;
        foreach (var (id, hash) in map)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(hash))
                continue;

            if (!first)
                sb.Append(',');

            sb.Append(id);
            sb.Append(':');
            sb.Append(hash);
            first = false;
        }

        return sb.ToString();
    }

    /// <summary>
    /// Возвращает локализованную строку, если <paramref name="keyOrText"/> является FTL-ключом, иначе исходный текст.
    /// </summary>
    public static string ResolveText(ILocalizationManager loc, string keyOrText)
    {
        if (string.IsNullOrEmpty(keyOrText))
            return string.Empty;

        return loc.TryGetString(keyOrText, out var localized) ? localized : keyOrText;
    }
}
