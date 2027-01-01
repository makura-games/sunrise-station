using Content.Shared._Sunrise.Photography;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Silicons;

[Serializable, NetSerializable]
public readonly record struct BorgPhoto(string Author, PhotoLink Link, TimeSpan Timestamp = default);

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
