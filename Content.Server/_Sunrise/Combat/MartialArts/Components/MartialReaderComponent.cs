using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Combat.MartialArts.Components;

[RegisterComponent]
public sealed partial class MartialReaderComponent : Component
{
    /// <summary>
    /// Книги, которые хранят отдельный прогресс этого читателя в режиме ReaderAndBook.
    /// </summary>
    public readonly HashSet<EntityUid> Books = [];

    /// <summary>
    /// Прогресс обучения режима Reader, принадлежащий телу читателя.
    /// </summary>
    public readonly Dictionary<MartialCourse, MartialProgress> Courses = [];
}

public readonly record struct MartialCourse(string Group, ProtoId<MartialArtPrototype> Style, bool Restricted, int LearningSteps);
