using Robust.Shared.Audio;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent]
public sealed partial class CogscarabShellComponent : Component
{
    [DataField]
    public EntityUid? Fabricator;

    [DataField]
    public SoundSpecifier BootSound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");
}
