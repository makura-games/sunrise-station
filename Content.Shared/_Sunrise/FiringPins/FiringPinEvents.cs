using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.FiringPins;

[Serializable, NetSerializable]
public sealed partial class FiringPinRemovalFinishEvent : DoAfterEvent
{
    public NetEntity Pin;
    public uint Revision;

    public FiringPinRemovalFinishEvent(NetEntity pin, uint revision)
    {
        Pin = pin;
        Revision = revision;
    }

    public override DoAfterEvent Clone() => new FiringPinRemovalFinishEvent(Pin, Revision);
}

[ByRefEvent]
public record struct FiringPinFireAttemptEvent(EntityUid User, EntityUid Gun, bool Cancelled = false);
