using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.DmArena;

[Serializable, NetSerializable]
public sealed class DmArenaJoinRequestEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class DmArenaStatusEvent(int count, bool open, TimeSpan? opensAt) : EntityEventArgs
{
    /// <summary>
    /// Число бойцов.
    /// </summary>
    public readonly int Count = count;

    /// <summary>
    /// Можно ли зайти сейчас.
    /// </summary>
    public readonly bool Open = open;

    /// <summary>
    /// Момент открытия по CurTime, не остаток времени.
    /// </summary>
    public readonly TimeSpan? OpensAt = opensAt;
}

[Serializable, NetSerializable]
public sealed class DmArenaRevivalOfferEvent : EntityEventArgs;

/// <summary>
/// Игрок согласился вернуться в тело.
/// </summary>
[Serializable, NetSerializable]
public sealed class DmArenaRevivalAcceptEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class DmArenaExitOfferEvent(bool hasBody) : EntityEventArgs
{
    /// <summary>
    /// Есть ли тело для возврата.
    /// </summary>
    public readonly bool HasBody = hasBody;
}

/// <summary>
/// Ответ выбывшего.
/// </summary>
[Serializable, NetSerializable]
public sealed class DmArenaExitChoiceEvent(bool stay) : EntityEventArgs
{
    /// <summary>
    /// true для возврата в бой.
    /// </summary>
    public readonly bool Stay = stay;
}
