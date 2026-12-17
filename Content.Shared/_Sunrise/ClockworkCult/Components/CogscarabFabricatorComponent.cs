using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Фабрикатор хранит готовые места и учитывает уже выпущенных скарабеев.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class CogscarabFabricatorComponent : Component
{
    /// <summary>
    /// Интервал производства дронов в секундах.
    /// </summary>
    [DataField]
    public float ProductionInterval = 120f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextProduction;

    /// <summary>
    /// Предельное число активных когскарабов этого фабрикатора.
    /// </summary>
    [DataField]
    public int MaxActiveDrones = 2;

    [DataField]
    public List<EntityUid> ProducedEntities = new();

    /// <summary>Готовые места, которые ещё не заняли призраки.</summary>
    [DataField]
    public int ReadySlots;

    public int OccupiedSlots => ReadySlots + ProducedEntities.Count;

    [DataField]
    public EntProtoId ScarabPrototype = "SunriseMobCogscarab";

    [DataField]
    public SoundSpecifier BootSound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");

    /// <summary>
    /// Необязательный звук производства оболочки (по умолчанию null, как в Paradise DM).
    /// </summary>
    [DataField]
    public SoundSpecifier? ProduceSound;
}

[Serializable, NetSerializable]
public enum CogscarabFabricatorLayers : byte
{
    Base,
}

[Serializable, NetSerializable]
public enum CogscarabFabricatorVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum CogscarabFabricatorVisualState : byte
{
    Off,
    On,
}
