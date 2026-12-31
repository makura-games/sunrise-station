using System.Buffers.Binary;
using System.IO;
using System.Threading.Tasks;
using Content.Shared._Sunrise.TTS;
using Prometheus;
using Robust.Shared.Network;
using Robust.Shared.Network.Transfer;
using Robust.Shared.Player;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.TTS;

/// <summary>
/// Отправляет озвучку через <see cref="ITransferManager"/>, не занимая очередь сетевых событий.
/// Для каждого игрока держит короткую очередь, чтобы медленный клиент не копил устаревшие реплики.
/// </summary>
/// <remarks>
/// Публичные методы вызываются только из главного потока.
/// </remarks>
public sealed partial class TtsTransferManager
{
    [Dependency] private ITransferManager _transfer = default!;
    [Dependency] private IRobustSerializer _serializer = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ILogManager _logMan = default!;

    private const int MaxPendingPackets = 16;
    private static readonly TimeSpan MaxPendingAge = TimeSpan.FromSeconds(5);

    private static readonly Counter SentBytes = Metrics.CreateCounter(
        "tts_sent_bytes",
        "Amount of TTS bytes sent to players.",
        "type");

    private static readonly Counter DroppedCount = Metrics.CreateCounter(
        "tts_dropped_count",
        "Amount of TTS packets dropped because the player could not receive them in time.",
        "type");

    private static readonly Histogram SendTimings = Metrics.CreateHistogram(
        "tts_send_timings",
        "Time between queueing a TTS packet and handing it over to the transport.",
        new HistogramConfiguration
        {
            Buckets = Histogram.ExponentialBuckets(.001, 2, 14),
        });

    /// <summary>
    /// Очередь существует, только пока для канала идёт отправка.
    /// </summary>
    private readonly Dictionary<INetChannel, List<PendingPacket>> _queues = new();

    private ISawmill _sawmill = default!;

    /// <summary>
    /// Регистрирует канал передачи озвучки. Вызывается один раз при запуске сервера.
    /// </summary>
    public void Initialize()
    {
        _sawmill = _logMan.GetSawmill("tts.transfer");
        _transfer.RegisterTransferMessage(TtsTransferProtocol.Key);
    }

    /// <summary>
    /// Отправляет одно и то же событие всем получателям, сериализуя его один раз.
    /// </summary>
    /// <param name="type">Вид озвучки для метрик.</param>
    public void Send(TtsTransferEvent ev, Filter recipients, string type)
    {
        if (recipients.Count == 0)
            return;

        var packet = CreatePacket(ev, type);
        foreach (var session in recipients.Recipients)
            Enqueue(session, packet);
    }

    /// <inheritdoc cref="Send(TtsTransferEvent, Filter, string)"/>
    public void Send(TtsTransferEvent ev, ICommonSession session, string type)
    {
        Enqueue(session, CreatePacket(ev, type));
    }

    private Packet CreatePacket(TtsTransferEvent ev, string type)
    {
        ev.SourceTick = _timing.CurTick;

        using var stream = new MemoryStream();
        stream.SetLength(TtsTransferProtocol.PrefixSize);
        stream.Position = TtsTransferProtocol.PrefixSize;
        _serializer.Serialize(stream, ev);

        var header = stream.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(header, header.Length - TtsTransferProtocol.PrefixSize);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(sizeof(int)), ev.Data.Length);
        return new Packet(header, ev.Data, type);
    }

    private void Enqueue(ICommonSession session, Packet packet)
    {
        var channel = session.Channel;
        if (!channel.IsConnected)
            return;

        var pending = new PendingPacket(packet, _timing.RealTime);
        if (!_queues.TryGetValue(channel, out var queue))
        {
            queue = [pending];
            _queues.Add(channel, queue);
            ProcessQueue(channel, queue);
            return;
        }

        if (queue.Count >= MaxPendingPackets)
        {
            // Управляющие события без записи важнее реплик, поэтому вытесняем их последними.
            var index = Math.Max(0, queue.FindIndex(item => item.Packet.Audio.Length > 0));
            DroppedCount.WithLabels(queue[index].Packet.Type).Inc();
            queue.RemoveAt(index);
        }

        queue.Add(pending);
    }

    private async void ProcessQueue(INetChannel channel, List<PendingPacket> queue)
    {
        while (queue.Count > 0 && channel.IsConnected)
        {
            var (packet, queuedAt) = queue[0];
            queue.RemoveAt(0);

            if (packet.Audio.Length > 0 && _timing.RealTime - queuedAt > MaxPendingAge)
            {
                DroppedCount.WithLabels(packet.Type).Inc();
                continue;
            }

            try
            {
                var stream = _transfer.StartTransfer(channel, TtsTransferProtocol.Key);

                // Запись в сокет не должна занимать главный поток.
                await Task.Run(() => WritePacket(stream, packet));

                SentBytes.WithLabels(packet.Type).Inc(packet.Header.Length + packet.Audio.Length);
                SendTimings.Observe((_timing.RealTime - queuedAt).TotalSeconds);
            }
            catch (Exception e)
            {
                if (channel.IsConnected)
                    _sawmill.Warning($"Failed to send TTS to {channel.UserName}: {e.Message}");
            }
        }

        _queues.Remove(channel);
    }

    private static async Task WritePacket(Stream stream, Packet packet)
    {
        await using (stream)
        {
            await stream.WriteAsync(packet.Header);
            await stream.WriteAsync(packet.Audio);
        }
    }

    private sealed record Packet(byte[] Header, byte[] Audio, string Type);

    private readonly record struct PendingPacket(Packet Packet, TimeSpan QueuedAt);
}
