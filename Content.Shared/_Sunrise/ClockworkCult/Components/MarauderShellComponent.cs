using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent]
public sealed partial class MarauderShellComponent : Component
{
    /// <summary>Длительность наказания чужака.</summary>
    [DataField]
    public TimeSpan NonCultistPenaltyDuration = TimeSpan.FromSeconds(10);

    [DataField]
    public EntProtoId MarauderPrototype = "SunriseMobClockworkMarauder";

    [DataField]
    public SoundSpecifier FormSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/constructform.ogg");
}
