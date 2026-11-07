using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class CogscarabShellComponent : Component
{
    [DataField]
    public EntProtoId ScarabMobPrototype = "SunriseMobCogscarab";

    [DataField]
    public EntityUid? Fabricator;

    [DataField]
    public SoundSpecifier BootSound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");
}
