using Content.Shared._Sunrise.Photography;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.CopyMachine;

[Serializable, NetSerializable]
public sealed class CopyMachinePrintMessage(string templateId) : BoundUserInterfaceMessage
{
    public string TemplateId { get; } = templateId;
}

[Serializable, NetSerializable]
public sealed class CopyMachineCopyMessage() : BoundUserInterfaceMessage
{
}

[Serializable, NetSerializable]
public sealed class CopyMachineCancelJobMessage(int index) : BoundUserInterfaceMessage
{
    public int Index { get; } = index;
}

[Serializable, NetSerializable]
public sealed class CopyMachineRequestPhotosMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class CopyMachinePhotosMessage(List<PhotoEntry> photos) : BoundUserInterfaceMessage
{
    public readonly List<PhotoEntry> Photos = photos;
}

[Serializable, NetSerializable]
public sealed class CopyMachinePrintPhotoMessage(PhotoLink photo) : BoundUserInterfaceMessage
{
    public readonly PhotoLink Photo = photo;
}
