using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Shared._Sunrise.Surveys;

namespace Content.Server._Sunrise.Surveys;

/// <summary>Преобразование схемы API v1 в ограниченный набор сетевых типов.</summary>
public static class SurveyMapper
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, false) },
    };

    private sealed record Form(int SchemaVersion, Guid Id, int Revision, string Kind,
        string Title, string? Description, int Priority, long MinPlaytimeSeconds, Question[] Questions,
        string? Category, string? RoleTracker, long? MaxPlaytimeSeconds, long MinRoleSeconds,
        Dictionary<string, SurveyTranslation>? Translations, int ResponsesCount = 0, string[]? Contexts = null);

    private sealed record Question(string Key, SurveyQuestionType? Type, string Label, string? Hint,
        bool Required, SurveyOption[]? Options, int MaxLength, int? MinSelections, int? MaxSelections,
        JsonElement VisibleIf, JsonElement EnabledIf, int? Page,
        Dictionary<string, SurveyTranslation>? Translations);

    public static SurveyDefinition Read(JsonElement element)
    {
        var form = element.Deserialize<Form>(JsonOptions) ?? throw new JsonException();
        if (form.SchemaVersion != 1 || form.Id == Guid.Empty || form.Revision <= 0 || form.Kind is not (SurveyDefinition.CommunityKind or SurveyDefinition.PlaytestKind) ||
            form.Title is not { Length: > 0 and <= 240 } || form.MinPlaytimeSeconds < 0 ||
            form.Questions is not { Length: >= 1 and <= 30 })
            throw new JsonException("Invalid survey header");

        if (form.Kind == SurveyDefinition.CommunityKind && form.Questions is not [{ Type: not (null or SurveyQuestionType.Text) }])
            throw new JsonException("A poll requires exactly one non-text question");

        var previous = new Dictionary<string, SurveyQuestion>();
        var questions = new List<SurveyQuestion>();
        foreach (var item in form.Questions)
        {
            var options = item.Options ?? [];
            var multi = item.Type == SurveyQuestionType.MultiChoice;
            var min = multi ? item.MinSelections ?? 1 : 1;
            var max = multi ? item.MaxSelections ?? options.Length : 1;
            var validOptions = item.Type switch
            {
                SurveyQuestionType.Scale => options.Length is >= 2 and <= 7,
                SurveyQuestionType.SingleChoice => options.Length is >= 2 and <= 16,
                SurveyQuestionType.MultiChoice => min >= 1 && min <= max && max <= options.Length && options.Length <= 16,
                SurveyQuestionType.Text => options.Length == 0 && item.MaxLength is >= 1 and <= 2000,
                SurveyQuestionType.Bool => options.Length == 0,
                _ => false,
            };
            if (!validOptions || item.Key is not { Length: > 0 and <= 64 } ||
                item.Label is not { Length: > 0 and <= 600 } ||
                options.Any(o => o.Key is not { Length: > 0 and <= 64 } || string.IsNullOrEmpty(o.Label)) ||
                options.Select(o => o.Key).Distinct().Count() != options.Length)
                throw new JsonException("Invalid question");

            var question = new SurveyQuestion
            {
                Key = item.Key,
                Page = item.Page ?? 1,
                Translations = item.Translations ?? new(),
                Label = item.Label,
                Type = item.Type!.Value,
                Hint = item.Hint ?? "",
                Required = item.Required,
                Options = options,
                MaxLength = item.MaxLength,
                MinSelections = min,
                MaxSelections = max,
                VisibleIf = Condition(item.VisibleIf, previous),
                EnabledIf = Condition(item.EnabledIf, previous),
            };
            previous.Add(item.Key, question);
            questions.Add(question);
        }

        return new SurveyDefinition
        {
            Id = form.Id,
            Revision = form.Revision,
            Title = form.Title,
            Kind = form.Kind,
            Category = form.Category ?? "",
            RoleTracker = form.RoleTracker,
            MaxPlaytimeSeconds = form.MaxPlaytimeSeconds == 0 ? null : form.MaxPlaytimeSeconds,
            MinRoleSeconds = form.MinRoleSeconds,
            Translations = form.Translations ?? new(),
            Description = form.Description ?? "",
            Priority = form.Priority,
            MinPlaytimeSeconds = form.MinPlaytimeSeconds,
            ResponsesCount = Math.Max(0, form.ResponsesCount),
            // Незнакомые типы условий пропускаем: сайт может узнать о новых раньше этой сборки.
            Contexts = (form.Contexts ?? []).Where(c => SurveyRoundContext.TryParse(c, out _, out _))
                .Distinct().Take(32).ToArray(),
            Questions = questions.ToArray(),
        };
    }

    private static SurveyCondition? Condition(JsonElement rule, Dictionary<string, SurveyQuestion> previous, int depth = 1)
    {
        if (depth == 1 && rule.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return null;
        if (depth > 4)
            throw new JsonException("Condition too deep");

        var all = rule.TryGetProperty("all", out var children);
        if (all || rule.TryGetProperty("any", out children))
        {
            if (children.GetArrayLength() is < 1 or > 8)
                throw new JsonException("Invalid group size");

            return new SurveyCondition
            {
                Operator = all ? SurveyOperator.All : SurveyOperator.Any,
                Children = children.EnumerateArray().Select(c => Condition(c, previous, depth + 1)!).ToArray(),
            };
        }

        var key = rule.GetProperty("question").GetString()!;
        var source = previous[key];
        var op = rule.GetProperty("operator").Deserialize<SurveyOperator>(JsonOptions);
        rule.TryGetProperty("value", out var value);
        var valid = op switch
        {
            SurveyOperator.Answered or SurveyOperator.NotAnswered => value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined,
            SurveyOperator.Eq or SurveyOperator.Neq when source.Type == SurveyQuestionType.Bool =>
                value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            SurveyOperator.Eq or SurveyOperator.Neq or SurveyOperator.Contains or SurveyOperator.NotContains =>
                (op is SurveyOperator.Contains or SurveyOperator.NotContains) == (source.Type == SurveyQuestionType.MultiChoice) &&
                source.Options.Any(o => o.Key == value.GetString()),
            _ => false,
        };
        if (!valid)
            throw new JsonException("Invalid condition");

        return new SurveyCondition
        {
            Question = key,
            Operator = op,
            Value = value.ValueKind == JsonValueKind.String ? value.GetString()! :
                value.ValueKind == JsonValueKind.True ? "true" : "false",
        };
    }

    public static Dictionary<string, object> Answers(SurveyDefinition form, SurveyAnswer[] answers)
    {
        var result = new Dictionary<string, object>();
        foreach (var answer in answers)
        {
            var type = form.Questions.First(q => q.Key == answer.Question).Type;
            result.Add(answer.Question, type switch
            {
                SurveyQuestionType.Bool => answer.Values[0] == "true",
                SurveyQuestionType.MultiChoice => answer.Values,
                _ => answer.Values[0],
            });
        }
        return result;
    }
}
