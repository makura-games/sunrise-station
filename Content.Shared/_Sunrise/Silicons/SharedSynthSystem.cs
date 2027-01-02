using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.Synth.EntitySystems;

public abstract class SharedSynthSystem : EntitySystem 
{
}

[Serializable, NetSerializable]
public sealed partial class SynthDrainPowerDoAfterEvent : SimpleDoAfterEvent
{
}