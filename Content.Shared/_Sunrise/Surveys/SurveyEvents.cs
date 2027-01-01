using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Surveys;

[Serializable, NetSerializable]
public enum SurveySource : byte
{
    Button,
    PostRound,
    Ghost,
}

[Serializable, NetSerializable]
public sealed class SurveyInteractionEvent(SurveySource source, Guid? started = null) : EntityEventArgs
{
    public SurveySource Source { get; } = source;
    public Guid? Started { get; } = started;
}

[Serializable, NetSerializable]
public enum SurveyResult : byte
{
    Success,
    Unavailable,
    Invalid,
    AlreadySubmitted,
    Closed,
    RevisionMismatch,
    InsufficientPlaytime,
    RateLimited,
}

public static class SurveyResultExtensions
{
    /// <summary>Повторять отправку этой версии опроса незачем: игроку она больше не доступна.</summary>
    public static bool IsFinal(this SurveyResult result) => result is SurveyResult.Success or SurveyResult.AlreadySubmitted
        or SurveyResult.Closed or SurveyResult.RevisionMismatch or SurveyResult.InsufficientPlaytime;
}

[Serializable, NetSerializable]
public sealed class RequestSurveysEvent(bool refresh = false) : EntityEventArgs
{
    public static readonly TimeSpan RefreshDelay = TimeSpan.FromSeconds(2);
    public bool Refresh { get; } = refresh;
}

[Serializable, NetSerializable]
public sealed class AvailableSurveysEvent(SurveyDefinition[] surveys, bool autoOpen, SurveyResult result) : EntityEventArgs
{
    public PetitionPage? Petitions { get; init; }
    public SurveyDefinition[] Surveys { get; } = surveys;
    public bool AutoOpen { get; } = autoOpen;

    /// <summary>Опросы из <see cref="Surveys"/>, подходящие к раунду игрока. В списке они идут первыми.</summary>
    public Guid[] Relevant { get; init; } = [];

    /// <summary>Вместе с каталогом нужно показать призраку приглашение пройти опрос.</summary>
    public bool GhostReminder { get; init; }

    /// <summary>Каталог пришёл без запроса клиента: обновляет счётчик на кнопке, но не открывает окно.</summary>
    public bool Passive { get; init; }
    public SurveyResult Result { get; } = result;
}

[Serializable, NetSerializable]
public sealed class SubmitSurveyEvent(Guid surveyId, int revision, SurveyAnswer[] answers) : EntityEventArgs
{
    public Guid SurveyId { get; } = surveyId;
    public int Revision { get; } = revision;
    public SurveyAnswer[] Answers { get; } = answers;
}

[Serializable, NetSerializable]
public sealed class SurveySubmissionResultEvent(Guid surveyId, SurveyResult result, string[] fields) : EntityEventArgs
{
    public Guid SurveyId { get; } = surveyId;
    public SurveyResult Result { get; } = result;
    public string[] Fields { get; } = fields;
}

[Serializable, NetSerializable]
public sealed record SurveyLibraryItem(Guid Id, string Title, bool CanView, string? SubmittedAt);

[Serializable, NetSerializable]
public sealed record SurveyCount(string Label, int Count);

[Serializable, NetSerializable]
public sealed record SurveyStat(string Label, int Answered, SurveyCount[] Options);

[Serializable, NetSerializable]
public sealed record SurveyReport(string Title, int Revision, int Total, SurveyStat[] Questions);

[Serializable, NetSerializable]
public sealed class RequestSurveyLibraryEvent(Guid? id, string locale) : EntityEventArgs
{
    public Guid? Id { get; } = id;
    public string Locale { get; } = locale;
}

[Serializable, NetSerializable]
public sealed class SurveyLibraryEvent(SurveyLibraryItem[]? items, SurveyReport? report) : EntityEventArgs
{
    public SurveyLibraryItem[]? Items { get; } = items;
    public SurveyReport? Report { get; } = report;
}
