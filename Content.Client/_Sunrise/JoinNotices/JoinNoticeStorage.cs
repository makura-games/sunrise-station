using System.Text;
using Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;
using Content.Shared._Sunrise.JoinNotices;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.JoinNotices;

/// <summary>
/// Утилиты хеширования, сериализации просмотренных уведомлений и разбора списков ID из CVar.
/// </summary>
public static class JoinNoticeStorage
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
        var sb = new StringBuilder();
        AppendField(sb, proto.ID);
        AppendField(sb, proto.Title);
        AppendField(sb, proto.Subtitle);
        AppendField(sb, proto.Message);
        AppendField(sb, proto.ActionText);
        AppendField(sb, proto.ActionUrl);
        return ComputeFnv1A64(sb.ToString());
    }

    /// <summary>
    /// Собирает все прототипы карточек <see cref="ExperimentalBuildFeaturePrototype"/>,
    /// относящиеся к указанной группе <paramref name="noticeId"/>, в детерминированном порядке.
    /// </summary>
    public static List<ExperimentalBuildFeaturePrototype> CollectFeatures(
        IPrototypeManager prototype,
        ProtoId<ExperimentalBuildNoticePrototype> noticeId)
    {
        var features = new List<ExperimentalBuildFeaturePrototype>();
        foreach (var feature in prototype.EnumeratePrototypes<ExperimentalBuildFeaturePrototype>())
        {
            if (feature.Notice == noticeId)
                features.Add(feature);
        }

        features.Sort(static (a, b) =>
        {
            var orderCompare = a.Order.CompareTo(b.Order);
            return orderCompare != 0
                ? orderCompare
                : string.Compare(a.ID, b.ID, StringComparison.Ordinal);
        });

        return features;
    }

    /// <summary>
    /// Вычисляет стабильный FNV-1a 64-bit хеш содержимого окна экспериментального билда и его карточек.
    /// </summary>
    public static string ComputeHash(
        ExperimentalBuildNoticePrototype proto,
        IReadOnlyList<ExperimentalBuildFeaturePrototype> features)
    {
        var sb = new StringBuilder();
        AppendField(sb, proto.ID);
        AppendField(sb, proto.WindowTitle);
        AppendField(sb, proto.Title);
        AppendField(sb, proto.Description);
        foreach (var feature in features)
        {
            AppendField(sb, feature.ID);
            AppendField(sb, feature.Name);
            AppendField(sb, feature.Description);
            AppendField(sb, feature.Tag);
        }

        return ComputeFnv1A64(sb.ToString());
    }

    private static void AppendField(StringBuilder sb, string? value)
    {
        var text = value ?? string.Empty;
        sb.Append(text.Length);
        sb.Append(':');
        sb.Append(text);
        sb.Append('|');
    }

    private static string ComputeFnv1A64(string input)
    {
        unchecked
        {
            var hash = 14695981039346656037UL;
            foreach (var c in input)
            {
                hash ^= c;
                hash *= 1099511628211UL;
            }

            return hash.ToString("X16");
        }
    }
}
