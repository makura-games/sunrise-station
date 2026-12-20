namespace Content.Server._Sunrise.ClockworkCult.Objectives;

/// <summary>Указывает общее условие культа и правило, которому принадлежит цель.</summary>
[RegisterComponent]
public sealed partial class ClockworkObjectiveConditionComponent : Component
{
    [DataField(required: true)]
    public ClockworkObjectiveKind Kind;

    internal EntityUid? Rule;
}

public enum ClockworkObjectiveKind : byte
{
    Power,
    Cultists,
    Beacons,
    Heart,
    Seals,
    Ratvar,
}
