using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.DmArena;

[Serializable, NetSerializable]
public sealed class DmArenaJoinRequestEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class DmArenaStatusEvent(int count, bool open, TimeSpan? opensAt) : EntityEventArgs
{
    public readonly int Count = count;
    public readonly bool Open = open;

    public readonly TimeSpan? OpensAt = opensAt;
}

[Serializable, NetSerializable]
public sealed class DmArenaRevivalOfferEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class DmArenaRevivalAcceptEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class DmArenaExitOfferEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class DmArenaExitChoiceEvent(bool stay) : EntityEventArgs
{
    public readonly bool Stay = stay;
}
