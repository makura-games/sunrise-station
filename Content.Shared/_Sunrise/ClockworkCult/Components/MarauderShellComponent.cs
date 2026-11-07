using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class MarauderShellComponent : Component
{
    [DataField]
    public EntProtoId MarauderPrototype = "SunriseMobClockworkMarauder";

    [DataField]
    public SoundSpecifier FormSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/constructform.ogg");
}
