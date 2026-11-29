using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Личное наведение к выбранной ритуальной зоне. Координаты карты не требуют присутствия грида в PVS.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkRitualGuidanceComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan ExpiresAt;

    [DataField, AutoNetworkedField]
    public MapCoordinates Target;

    [DataField, AutoNetworkedField]
    public ClockworkRitualGuidanceState State;

    /// <summary>
    /// Серверная привязка к правилу и позиции в списке; штатная замена зоны сохраняет её позицию.
    /// </summary>
    [DataField]
    public EntityUid Rule;

    [DataField]
    public int ZoneIndex;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;
}

[Serializable, NetSerializable]
public enum ClockworkRitualGuidanceState : byte
{
    Unavailable,
    OtherMap,
    Tracking,
    InsideZone,
}
