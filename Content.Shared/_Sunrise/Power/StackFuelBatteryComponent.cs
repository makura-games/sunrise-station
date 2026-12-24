using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Power;

/// <summary>
/// Батарея, которую заряжают материалами прямо из руки, например плазмой.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(StackFuelBatterySystem))]
public sealed partial class StackFuelBatteryComponent : Component
{
    /// <summary>
    /// Сколько джоулей даёт одна единица каждого материала.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<ProtoId<StackPrototype>, float> Fuels = new();

    /// <summary>
    /// Звук загрузки материала.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound = new SoundPathSpecifier("/Audio/Machines/id_swipe.ogg", AudioParams.Default.WithVolume(-4f));
}
