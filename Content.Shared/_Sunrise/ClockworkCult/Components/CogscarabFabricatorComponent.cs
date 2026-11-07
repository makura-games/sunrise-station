using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Fabricator structure that automatically manufactures cogscarab shells for the cult.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class CogscarabFabricatorComponent : Component
{
    /// <summary>
    /// Time interval between drone fabrication cycles in seconds.
    /// </summary>
    [DataField]
    public float ProductionInterval = 120f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextProduction;

    /// <summary>
    /// Maximum number of active cogscarabs produced by this fabricator.
    /// </summary>
    [DataField]
    public int MaxActiveDrones = 2;

    [DataField]
    public List<EntityUid> ProducedEntities = new();

    [DataField]
    public EntProtoId ShellPrototype = "SunriseCogscarabShell";

    [DataField]
    public SoundSpecifier ProduceSound = new SoundPathSpecifier("/Audio/Machines/printer.ogg");
}
