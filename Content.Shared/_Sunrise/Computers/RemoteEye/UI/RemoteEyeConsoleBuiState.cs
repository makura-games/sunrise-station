using Robust.Shared.Serialization;

using Content.Shared._Sunrise.Antags.Abductor;

namespace Content.Shared._Sunrise.Computers.RemoteEye;

[Serializable, NetSerializable]
public sealed class RemoteEyeConsoleBuiState : BoundUserInterfaceState
{
    public required Dictionary<int, StationBeacons> Stations { get; init; }
    public required Color Color { get; init; }
}

