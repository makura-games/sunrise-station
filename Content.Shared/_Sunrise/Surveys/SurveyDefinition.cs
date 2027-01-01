using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Surveys;

[Serializable, NetSerializable]
public enum SurveyQuestionType : byte
{
    Scale,
    SingleChoice,
    MultiChoice,
    Bool,
    Text,
}

[Serializable, NetSerializable]
public enum SurveyOperator : byte
{
    All,
    Any,
    Answered,
    NotAnswered,
    Eq,
    Neq,
    Contains,
    NotContains,
}

[Serializable, NetSerializable]
public sealed class SurveyCondition
{
    public SurveyOperator Operator { get; init; }
    public string Question { get; init; } = "";
    public string Value { get; init; } = "";
    public SurveyCondition[] Children { get; init; } = [];
}

[Serializable, NetSerializable]
public sealed class SurveyTranslation
{
    public string Label { get; init; } = "";
    public string? Hint { get; init; }
}

[Serializable, NetSerializable]
public sealed class SurveyOption
{
    public required string Key { get; init; }
    public Dictionary<string, SurveyTranslation> Translations { get; init; } = new();
    public required string Label { get; init; }
    public double? NumericValue { get; init; }
    public string? Tone { get; init; }
}

[Serializable, NetSerializable]
public sealed class SurveyQuestion
{
    public required string Key { get; init; }
    public required SurveyQuestionType Type { get; init; }
    public Dictionary<string, SurveyTranslation> Translations { get; init; } = new();
    public required string Label { get; init; }
    public string Hint { get; init; } = "";
    public int Page { get; init; } = 1;
    public bool Required { get; init; }
    public SurveyOption[] Options { get; init; } = [];
    public int MaxLength { get; init; }
    public int MinSelections { get; init; } = 1;
    public int MaxSelections { get; init; } = 1;
    public SurveyCondition? VisibleIf { get; init; }
    public SurveyCondition? EnabledIf { get; init; }
}

[Serializable, NetSerializable]
public sealed class SurveyDefinition
{
    public const string CommunityKind = "community";
    public const string PlaytestKind = "playtest";

    /// <summary>Голосование из одного вопроса. Остальные опросы — анкеты.</summary>
    public bool IsVote => Kind == CommunityKind;

    public required Guid Id { get; init; }
    public required int Revision { get; init; }
    public required string Kind { get; init; }
    public required string Title { get; init; }
    public string Description { get; init; } = "";
    public Dictionary<string, SurveyTranslation> Translations { get; init; } = new();
    public string Category { get; init; } = "";
    public string? RoleTracker { get; init; }
    public long? MaxPlaytimeSeconds { get; init; }
    public long MinRoleSeconds { get; init; }
    public int Priority { get; init; }
    public long MinPlaytimeSeconds { get; init; }
    public int ResponsesCount { get; init; }

    /// <summary>
    /// Условия привязки к раунду в виде <c>тип:ID прототипа</c>, где тип — job, department, antag, preset или rule.
    /// Достаточно совпадения одного условия. Пустой массив означает общий опрос.
    /// </summary>
    public string[] Contexts { get; init; } = [];
    public required SurveyQuestion[] Questions { get; init; }
}

/// <summary>Для bool передаётся "true" или "false", для множественного выбора — массив ключей.</summary>
[Serializable, NetSerializable]
public sealed class SurveyAnswer(string question, string[] values)
{
    public string Question { get; } = question;
    public string[] Values { get; } = values;
}
