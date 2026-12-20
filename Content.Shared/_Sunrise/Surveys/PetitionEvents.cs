using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Surveys;

[Serializable, NetSerializable]
public enum PetitionAction : byte
{
    List,
    Propose,
    Sign,
    Withdraw,
}

[Serializable, NetSerializable]
public sealed record PetitionItem(Guid Id, string Title, string Description, int Goal, long MinPlaytimeSeconds,
    bool Paused, bool Eligible, int Signatures, bool Signed)
{
    public string? Author { get; init; }
}

[Serializable, NetSerializable]
public sealed record PetitionProposal(Guid Id, string Title, string Description, string State,
    string Created, int Goal, int Signatures);

[Serializable, NetSerializable]
public sealed record PetitionPage(PetitionItem[] Items, bool HasMore, bool Pending)
{
    public PetitionProposal[] Proposals { get; init; } = [];
    public int Total { get; init; }
    public int OwnTotal { get; init; }
    public const int Size = 10;
}

[Serializable, NetSerializable]
public sealed class PetitionRequestEvent(PetitionAction action, int page, Guid id = default,
    string title = "", string description = "") : EntityEventArgs
{
    public PetitionAction Action { get; } = action;
    public int Page { get; } = page;
    public Guid Id { get; } = id;
    public string Title { get; } = title;
    public string Description { get; } = description;
}

[Serializable, NetSerializable]
public sealed class PetitionResponseEvent(SurveyResult result, PetitionPage? data = null) : EntityEventArgs
{
    public SurveyResult Result { get; } = result;
    public PetitionPage? Data { get; } = data;
}
