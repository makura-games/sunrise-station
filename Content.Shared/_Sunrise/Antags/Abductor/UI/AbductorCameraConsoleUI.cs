using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using static Content.Shared.Pinpointer.SharedNavMapSystem;

namespace Content.Shared._Sunrise.Antags.Abductor;

[Serializable, NetSerializable]
public sealed class AbductorCameraConsoleBuiState : BoundUserInterfaceState
{
    public required Dictionary<int, StationBeacons> Stations { get; init; }
}

[Serializable, NetSerializable]
public sealed class AbductorConsoleBuiState : BoundUserInterfaceState
{
    public NetEntity? Target { get; init; }
    public string TargetName { get; init; } = string.Empty;
    public string? VictimName { get; init; }
    public bool AlienPadFound { get; init; }
    public bool ExperimentatorFound { get; init; }
    public bool DispencerFound { get; init; }
    public bool ArmorFound { get; init; }
    public bool ArmorLocked { get; init; }
    public AbductorArmorModeType CurrentArmorMode { get; init; }
    public int? CurrentBalance { get; init; }
    public List<string> AvailableAppearances { get; init; } = new();
    public string? SelectedAppearance { get; init; }
}

[Serializable, NetSerializable]
public sealed class AbductorAppearanceEntry(NetEntity entity, string name)
{
    public NetEntity Entity = entity;
    public string Name = name;
}

[Serializable, NetSerializable]
public sealed class AbductorGizmoDisguisesState(List<AbductorAppearanceEntry> appearances, NetEntity? selected) : BoundUserInterfaceState
{
    public List<AbductorAppearanceEntry> Appearances = appearances;
    public NetEntity? Selected = selected;
}

[Serializable, NetSerializable]
public sealed class AbductorSelectAppearanceMessage(NetEntity appearance) : BoundUserInterfaceMessage
{
    public NetEntity Appearance = appearance;
}

[Serializable, NetSerializable]
public sealed class AbductorOpenAppearanceSelectorMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class StationBeacons
{
    public required int StationId { get; init; }
    public required string Name { get; init; }
    public required List<NavMapBeacon> Beacons { get; init; }
}
[Serializable, NetSerializable]
public sealed class AbductorBeaconChosenBuiMsg : BoundUserInterfaceMessage
{
    public required NavMapBeacon Beacon { get; init; }
}
[Serializable, NetSerializable]
public sealed class AbductorAttractBuiMsg : BoundUserInterfaceMessage
{
}
[Serializable, NetSerializable]
public sealed class AbductorCompleteExperimentBuiMsg : BoundUserInterfaceMessage
{
}

[Serializable, NetSerializable]
public sealed class AbductorVestModeChangeBuiMsg : BoundUserInterfaceMessage
{
    public required AbductorArmorModeType Mode { get; init; }
}

[Serializable, NetSerializable]
public sealed class AbductorItemBuyedBuiMsg : BoundUserInterfaceMessage
{
    public required EntProtoId Item { get; init; }
    public required int Price { get; init; }
}

[Serializable, NetSerializable]
public sealed class AbductorLockBuiMsg : BoundUserInterfaceMessage
{
}
