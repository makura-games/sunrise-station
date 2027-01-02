using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.TTS;

/// <summary>
/// Событие озвучки, которое сервер отправляет через <c>TtsTransferManager</c>, а не через <c>RaiseNetworkEvent</c>.
/// </summary>
/// <remarks>
/// Запись не сериализуется вместе с событием: она передаётся отдельно одним общим буфером для всех получателей.
/// При отправке через <c>RaiseNetworkEvent</c> клиент получит событие без звука.
/// </remarks>
[Serializable, NetSerializable]
public abstract class TtsTransferEvent : EntityEventArgs
{
    [NonSerialized]
    private byte[]? _data;

    /// <summary>
    /// Тик отправки. Клиент обрабатывает событие только после применения состояния этого тика,
    /// иначе реплика может обогнать появление говорящего.
    /// </summary>
    public GameTick SourceTick;

    /// <summary>
    /// Запись в формате, который вернул сервис озвучки. Пустая у управляющих событий.
    /// </summary>
    public byte[] Data
    {
        get => _data ?? [];
        set => _data = value;
    }
}

/// <summary>
/// Формат передачи: длина события и длина записи (int32 little-endian), затем событие и запись.
/// </summary>
public static class TtsTransferProtocol
{
    public const string Key = "SunriseTts";
    public const int PrefixSize = sizeof(int) * 2;
    public const int MaxEventSize = 64 * 1024;
    public const int MaxAudioSize = 16 * 1024 * 1024;
}
