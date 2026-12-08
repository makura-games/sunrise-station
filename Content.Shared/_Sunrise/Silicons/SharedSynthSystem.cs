using Content.Shared.DoAfter;
using Content.Shared.Movement.Systems;
using Content.Shared.Synth.Components;
using Robust.Shared.Serialization;

namespace Content.Shared.Synth.EntitySystems;

public abstract class SharedSynthSystem : EntitySystem
{
    [Dependency] private readonly SharedJetpackSystem _jetpack = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SynthComponent, RefreshMovementSpeedModifiersEvent>();
    }
}

[Serializable, NetSerializable]
public sealed partial class SynthDrainPowerDoAfterEvent : SimpleDoAfterEvent
{

}