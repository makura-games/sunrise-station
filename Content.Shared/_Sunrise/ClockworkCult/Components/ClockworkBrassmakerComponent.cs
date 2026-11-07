using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Brassmaker item component that produces brass sheets on cooldown (15 seconds).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class ClockworkBrassmakerComponent : Component
{
    [DataField]
    public float Cooldown = 15f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUse;

    [DataField]
    public EntProtoId BrassPrototype = "SheetBrass1";

    [DataField]
    public SoundSpecifier ProduceSound = new SoundPathSpecifier("/Audio/Machines/blender.ogg");
}
