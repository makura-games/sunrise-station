using System.Buffers.Binary;
using System.IO;
using System.Threading.Tasks;
using Content.Shared._Sunrise.TTS;
using Robust.Client.Timing;
using Robust.Shared.Network;
using Robust.Shared.Network.Transfer;
using Robust.Shared.Serialization;

namespace Content.Client._Sunrise.TTS;

/// <summary>
/// Принимает озвучку через <see cref="ITransferManager"/> и поднимает её как обычное сетевое событие.
/// </summary>
public sealed partial class TtsTransferManager
{
    [Dependency] private ITransferManager _transfer = default!;
    [Dependency] private IRobustSerializer _serializer = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IClientGameTiming _timing = default!;
    [Dependency] private ILogManager _logMan = default!;

    private static readonly TimeSpan TickPollInterval = TimeSpan.FromMilliseconds(5);

    private ISawmill _sawmill = default!;
    private Task _lastReceive = Task.CompletedTask;

    /// <summary>
    /// Регистрирует обработчик входящей озвучки. Вызывается один раз при запуске клиента.
    /// </summary>
    public void Initialize()
    {
        _sawmill = _logMan.GetSawmill("tts.transfer");
        _transfer.RegisterTransferMessage(TtsTransferProtocol.Key, OnTransferReceived);
    }

    private void OnTransferReceived(TransferReceivedEvent transfer)
    {
        _lastReceive = Receive(transfer, _lastReceive);
    }

    private async Task Receive(TransferReceivedEvent transfer, Task previous)
    {
        TtsTransferEvent? ev = null;
        try
        {
            var (header, audio) = await Task.Run(() => ReadPacket(transfer.DataStream));
            using var stream = new MemoryStream(header);
            ev = _serializer.Deserialize<TtsTransferEvent>(stream);
            ev.Data = audio;
        }
        catch (Exception e)
        {
            if (IsCurrent(transfer.Channel))
                _sawmill.Warning($"Failed to receive TTS: {e.Message}");
        }

        // Чтение идёт параллельно, но события сохраняют порядок отправки: остановка не обгонит свою реплику.
        await previous;

        // Канал не связан с игровыми состояниями: ждём тик отправки, иначе говорящего может ещё не быть на клиенте.
        while (ev != null && IsCurrent(transfer.Channel) && _timing.LastRealTick < ev.SourceTick)
            await Task.Delay(TickPollInterval);

        if (ev == null || !IsCurrent(transfer.Channel))
            return;

        try
        {
            // Приведение к object выбирает перегрузку, которая рассылает событие по его настоящему типу.
            _entities.EventBus.RaiseEvent(EventSource.Network, (object) ev);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to handle TTS event: {e}");
        }
    }

    private bool IsCurrent(INetChannel channel)
    {
        return channel.IsConnected && _net.ServerChannel == channel;
    }

    private static async Task<(byte[] Header, byte[] Audio)> ReadPacket(Stream stream)
    {
        await using (stream)
        {
            var prefix = await ReadBytes(stream, TtsTransferProtocol.PrefixSize);
            var headerSize = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            var audioSize = BinaryPrimitives.ReadInt32LittleEndian(prefix.AsSpan(sizeof(int)));

            if (headerSize is <= 0 or > TtsTransferProtocol.MaxEventSize ||
                audioSize is < 0 or > TtsTransferProtocol.MaxAudioSize)
            {
                throw new InvalidDataException($"Invalid TTS packet size: {headerSize}, {audioSize}");
            }

            return (await ReadBytes(stream, headerSize), await ReadBytes(stream, audioSize));
        }
    }

    private static async Task<byte[]> ReadBytes(Stream stream, int size)
    {
        var buffer = new byte[size];
        var offset = 0;
        while (offset < size)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset));
            if (read == 0)
                throw new IOException("TTS packet ended unexpectedly.");

            offset += read;
        }

        return buffer;
    }
}
