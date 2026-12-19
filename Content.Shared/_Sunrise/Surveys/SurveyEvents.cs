using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Surveys;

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
