using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Combat.MartialArts.Components;

[RegisterComponent]
public sealed partial class MartialReaderComponent : Component
{
    public readonly HashSet<EntityUid> Books = [];
    public readonly Dictionary<MartialCourse, MartialProgress> Courses = [];
}

public readonly record struct MartialCourse(string Group, ProtoId<MartialArtPrototype> Style, bool Restricted, int LearningSteps);
