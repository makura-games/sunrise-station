using System.Globalization;
using System.Text;
using Content.Sunrise.Interfaces.Shared;

namespace Content.Client._Sunrise.SponsorInventory;

/// <summary>
/// Текст <c>manifest.json</c> выгрузки каталога. Формат принимает сайт, поэтому поля можно только добавлять.
/// </summary>
/// <remarks>
/// System.Text.Json клиентскому контенту недоступен, поэтому манифест собирается вручную.
/// </remarks>
internal static class SponsorInventoryExportManifest
{
    public const int FormatVersion = 1;

    /// <param name="jobNames">Названия должностей из ограничений предметов по идентификатору прототипа.</param>
    /// <param name="departmentNames">Названия отделов из ограничений предметов по идентификатору прототипа.</param>
    public static string Build(
        string project,
        string catalogVersion,
        DateTime exportedAtUtc,
        string locale,
        int imageSize,
        IReadOnlyList<SponsorInventoryExportManifestItem> items,
        IReadOnlyDictionary<string, string> jobNames,
        IReadOnlyDictionary<string, string> departmentNames)
    {
        var builder = new StringBuilder();
        builder.Append("{\n");
        builder.Append("  \"formatVersion\": ").Append(FormatVersion).Append(",\n");
        builder.Append("  \"project\": ");
        AppendJsonString(builder, project);
        builder.Append(",\n  \"catalogVersion\": ");
        AppendJsonString(builder, catalogVersion);
        builder.Append(",\n  \"exportedAt\": ");
        AppendJsonString(builder, exportedAtUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        builder.Append(",\n  \"locale\": ");
        AppendJsonString(builder, locale);
        builder.Append(",\n  \"imageSize\": ").Append(imageSize).Append(",\n");
        builder.Append("  \"items\": [");

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            builder.Append(i == 0 ? "\n" : ",\n");
            builder.Append("    {\n      \"id\": ");
            AppendJsonString(builder, item.Id);
            builder.Append(",\n      \"kind\": ");
            AppendJsonString(builder, SponsorInventoryContract.ToContractString(item.Kind));
            builder.Append(",\n      \"prototype\": ");
            AppendJsonString(builder, item.Prototype);
            builder.Append(",\n      \"name\": ");
            AppendJsonString(builder, item.Name);
            builder.Append(",\n      \"description\": ");
            AppendJsonString(builder, item.Description);
            builder.Append(",\n      \"image\": ");
            if (item.Image == null)
                builder.Append("null");
            else
                AppendJsonString(builder, item.Image);

            builder.Append(",\n      \"prototypeMissing\": ");
            builder.Append(item.PrototypeMissing ? "true" : "false");
            builder.Append("\n    }");
        }

        builder.Append(items.Count == 0 ? "],\n" : "\n  ],\n");
        builder.Append("  \"usageNames\": {\n    \"jobs\": ");
        AppendNames(builder, jobNames);
        builder.Append(",\n    \"departments\": ");
        AppendNames(builder, departmentNames);
        builder.Append("\n  }\n");
        builder.Append("}\n");
        return builder.ToString();
    }

    /// <summary>
    /// Собирает названия должностей и отделов, упомянутых в ограничениях предметов.
    /// Идентификатор, для которого название не нашлось, в словари не попадает.
    /// </summary>
    /// <param name="getJobName">Название должности по идентификатору прототипа или null, если прототипа нет.</param>
    /// <param name="getDepartmentName">Название отдела по идентификатору прототипа или null, если прототипа нет.</param>
    public static void CollectUsageNames(
        IEnumerable<SponsorInventoryItemInfo> items,
        Func<string, string?> getJobName,
        Func<string, string?> getDepartmentName,
        out Dictionary<string, string> jobNames,
        out Dictionary<string, string> departmentNames)
    {
        jobNames = new Dictionary<string, string>();
        departmentNames = new Dictionary<string, string>();

        foreach (var item in items)
        {
            AddNames(jobNames, item.Usage.Jobs, getJobName);
            AddNames(jobNames, item.Usage.ExcludeJobs, getJobName);
            AddNames(departmentNames, item.Usage.Departments, getDepartmentName);
        }
    }

    private static void AddNames(Dictionary<string, string> names, string[] ids, Func<string, string?> getName)
    {
        foreach (var id in ids)
        {
            if (!names.ContainsKey(id) && getName(id) is { } name)
                names.Add(id, name);
        }
    }

    // Ключи идут в порядке кодов символов: повторная выгрузка того же каталога даёт тот же текст.
    private static void AppendNames(StringBuilder builder, IReadOnlyDictionary<string, string> names)
    {
        if (names.Count == 0)
        {
            builder.Append("{}");
            return;
        }

        var ids = new List<string>(names.Keys);
        ids.Sort(StringComparer.Ordinal);

        builder.Append('{');
        for (var i = 0; i < ids.Count; i++)
        {
            builder.Append(i == 0 ? "\n      " : ",\n      ");
            AppendJsonString(builder, ids[i]);
            builder.Append(": ");
            AppendJsonString(builder, names[ids[i]]);
        }

        builder.Append("\n    }");
    }

    private static void AppendJsonString(StringBuilder builder, string value)
    {
        builder.Append('"');
        foreach (var symbol in value)
        {
            switch (symbol)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    if (symbol < ' ')
                        builder.Append("\\u").Append(((int) symbol).ToString("x4", CultureInfo.InvariantCulture));
                    else
                        builder.Append(symbol);
                    break;
            }
        }

        builder.Append('"');
    }
}

/// <summary>
/// Предмет каталога в том виде, в каком он записывается в манифест выгрузки.
/// </summary>
internal readonly record struct SponsorInventoryExportManifestItem(
    string Id,
    SponsorInventoryItemKind Kind,
    string Prototype,
    string Name,
    string Description,
    string? Image,
    bool PrototypeMissing);
