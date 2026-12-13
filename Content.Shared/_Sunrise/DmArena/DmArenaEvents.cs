using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.DmArena;

/// <summary>
/// Призрак просит войти на арену.
/// </summary>
[Serializable, NetSerializable]
public sealed class DmArenaJoinRequestEvent : EntityEventArgs;

/// <summary>
/// Состояние арены для кнопки призрака.
/// </summary>
[Serializable, NetSerializable]
public sealed class DmArenaStatusEvent(int count, bool open, TimeSpan? opensAt) : EntityEventArgs
{
    public readonly int Count = count;
    public readonly bool Open = open;

    /// <summary>
    /// Серверное время открытия, пока идёт обратный отсчёт.
    /// </summary>
    public readonly TimeSpan? OpensAt = opensAt;
}

/// <summary>
/// Прежнее тело игрока снова живо.
/// </summary>
[Serializable, NetSerializable]
public sealed class DmArenaRevivalOfferEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class DmArenaRevivalAcceptEvent : EntityEventArgs;

/// <summary>
/// Выбывшему предлагают вернуться в бой или в своё тело.
/// </summary>
[Serializable, NetSerializable]
public sealed class DmArenaExitOfferEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class DmArenaExitChoiceEvent(bool stay) : EntityEventArgs
{
    public readonly bool Stay = stay;
}
