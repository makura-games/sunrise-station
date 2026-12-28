using Content.Shared._Sunrise.Photography;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Silicons;

[Serializable, NetSerializable]
public enum StationAiNavigationKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum StationAiBorgsKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public readonly record struct StationAiDestination(NetEntity Target, string Name, bool IsBorg, BorgTelemetry? Status = null);

[Serializable, NetSerializable]
public readonly record struct BorgTelemetry(int Health, int Charge, string Model, string Module, string Area,
    bool Online, bool CanJump, bool CanTrack, bool Locked, bool CanControl, bool CanDisable, bool HasBrain, int Modules);

[Serializable, NetSerializable]
public readonly record struct BorgPhoto(string Author, PhotoLink Link, TimeSpan Timestamp = default);

[Serializable, NetSerializable]
public sealed class StationAiTrackMessage(NetEntity target) : BoundUserInterfaceMessage
{
    public readonly NetEntity Target = target;
}

[Serializable, NetSerializable]
public sealed class BorgLockMessage(string address) : BoundUserInterfaceMessage
{
    public readonly string Address = address;
}

[Serializable, NetSerializable]
public sealed class StationAiNavigationState(List<StationAiDestination> destinations) : BoundUserInterfaceState
{
    public readonly List<StationAiDestination> Destinations = destinations;
}

[Serializable, NetSerializable]
public sealed class StationAiBorgsState(List<StationAiDestination> destinations, NetEntity? tracking = null, bool destroyCooldown = false) : BoundUserInterfaceState
{
    public readonly NetEntity? Tracking = tracking;
    public readonly bool DestroyCooldown = destroyCooldown;
    public readonly List<StationAiDestination> Destinations = destinations;
}

[Serializable, NetSerializable]
public sealed class StationAiJumpMessage(NetEntity target) : BoundUserInterfaceMessage
{
    public readonly NetEntity Target = target;
}

[Serializable, NetSerializable]
public enum BorgCommand : byte
{
    Lock,
    Release,
    Disable,
    Destroy,
}

[Serializable, NetSerializable]
public sealed class StationAiBorgCommandMessage(NetEntity target, BorgCommand command) : BoundUserInterfaceMessage
{
    public readonly NetEntity Target = target;
    public readonly BorgCommand Command = command;
}

/// <summary>
/// Завершает сброс прошивки киборга мультитулом при открытой панели техобслуживания.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class BorgResetDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public enum SiliconGalleryKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class SiliconGalleryState(List<BorgPhoto> photos, bool isBorg, List<BorgPhoto>? shared = null, bool failed = false) : BoundUserInterfaceState
{
    public const int BorgCapacity = 50;
    public const int AiCapacity = 100;
    public readonly List<BorgPhoto> Photos = photos;
    public readonly List<BorgPhoto>? Shared = shared;
    public readonly bool IsBorg = isBorg;
    public readonly bool Failed = failed;
}

[Serializable, NetSerializable]
public sealed class SiliconSnapshotMessage(PhotoAim aim, bool flash) : BoundUserInterfaceMessage
{
    public readonly PhotoAim Aim = aim;
    public readonly bool Flash = flash;
}

[Serializable, NetSerializable]
public sealed class SiliconDeletePhotoMessage(Guid reference) : BoundUserInterfaceMessage
{
    public readonly Guid Reference = reference;
}
