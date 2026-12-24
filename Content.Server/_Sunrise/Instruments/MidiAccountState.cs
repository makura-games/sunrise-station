using System.Numerics;
using Content.Shared.Instruments;
using Robust.Shared.Audio.Midi;

// ReSharper disable once CheckNamespace
namespace Content.Server.Instruments;

[Flags]
internal enum MidiViolation
{
    None = 0,
    PacketSize = 1 << 0,
    EventRate = 1 << 1,
    PacketRate = 1 << 2,
    InvalidData = 1 << 3,
    InvalidTick = 1 << 4,
    Polyphony = 1 << 5,
    SameTick = 1 << 6,
    ProgramRate = 1 << 7,
    BankRate = 1 << 8,
    ControlRate = 1 << 9,
    PitchRate = 1 << 10,
    ResetRate = 1 << 11,
}

/// <summary>
/// Общий для всех инструментов аккаунта трафик за последнюю секунду и предупреждения за раунд.
/// </summary>
internal sealed class MidiAccountState
{
    internal const int BanThreshold = 3;
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(1);
    private readonly Queue<(TimeSpan Time, Traffic Traffic)> _batches = new();
    private Traffic _total;
    private TimeSpan _nextWarning;

    internal int Warnings { get; private set; }
    internal int FlagCount { get; private set; }
    internal bool Banned => Warnings >= BanThreshold;
    internal string BanReason => $"Anticheat: SoB check :(flags={FlagCount}, warns={Warnings}/{BanThreshold})";

    // Не читаем содержимое слишком больших пакетов и не даём очереди расти при перегрузке.
    internal MidiViolation RecordBatch(InstrumentMidiEventEvent msg, TimeSpan now,
        int maxBatch, int maxEvents, int maxBatches, out RobustMidiEvent[] events)
    {
        while (_batches.TryPeek(out var oldest) && now - oldest.Time >= Window)
            _total.Add(_batches.Dequeue().Traffic, -1);

        var flags = MidiViolation.None;
        events = [];
        var batch = new Traffic { Events = msg.EventCount };
        if (msg.EventCount == 0 || msg.EventCount > Math.Min(maxBatch, MidiEventBatch.Capacity))
            flags |= MidiViolation.PacketSize;

        if (_batches.Count >= maxBatches)
            flags |= MidiViolation.PacketRate;

        // Сохраняем и отклонённые пакеты до насыщения обоих счётчиков.
        // При переполнении старейшие записи истекут до следующего разрешённого пакета.
        if (_batches.Count >= Math.Max(1, Math.Max(maxBatches, maxEvents)))
            _total.Add(_batches.Dequeue().Traffic, -1);

        if (flags == MidiViolation.None)
        {
            events = msg.MidiEvent;
            if (events.Length != msg.EventCount)
                flags |= MidiViolation.InvalidData;

            foreach (var ev in events)
            {
                if (!InstrumentMidiValidation.IsValidEvent(ev))
                    flags |= MidiViolation.InvalidData;

                switch (ev.MidiCommand)
                {
                    case RobustMidiCommand.ProgramChange:
                        batch.Programs++;
                        break;
                    case RobustMidiCommand.ControlChange when ev.Control is 0 or 32:
                        batch.Banks++;
                        break;
                    case RobustMidiCommand.ControlChange:
                        batch.Controls++;
                        break;
                    case RobustMidiCommand.PitchBend:
                        batch.Pitches++;
                        break;
                    case RobustMidiCommand.SystemMessage when ev.Status == 0xFF && ev.Data1 == 0:
                        batch.Resets++;
                        break;
                }
            }
        }

        _batches.Enqueue((now, batch));
        _total.Add(batch, 1);
        if (_total.Events > maxEvents)
            flags |= MidiViolation.EventRate;
        if (_total.Programs > 20)
            flags |= MidiViolation.ProgramRate;
        // Выбор банка может потребовать двух команд на каждый из 16 каналов.
        if (_total.Banks > 32)
            flags |= MidiViolation.BankRate;
        if (_total.Controls > 96)
            flags |= MidiViolation.ControlRate;
        if (_total.Pitches > 96)
            flags |= MidiViolation.PitchRate;
        if (_total.Resets > 4)
            flags |= MidiViolation.ResetRate;

        return flags;
    }

    internal bool TryWarn(MidiViolation flags, TimeSpan now)
    {
        // Один всплеск доставки и большой аккорд сами по себе не доказывают нарушение.
        if (Banned || now < _nextWarning || (flags & ~(MidiViolation.SameTick | MidiViolation.PacketRate)) == 0)
            return false;

        Warnings++;
        FlagCount += BitOperations.PopCount((uint) flags);
        _nextWarning = now + Window;
        return true;
    }

    private struct Traffic
    {
        internal int Events;
        internal int Programs;
        internal int Banks;
        internal int Controls;
        internal int Pitches;
        internal int Resets;

        internal void Add(Traffic batch, int sign)
        {
            Events += sign * batch.Events;
            Programs += sign * batch.Programs;
            Banks += sign * batch.Banks;
            Controls += sign * batch.Controls;
            Pitches += sign * batch.Pitches;
            Resets += sign * batch.Resets;
        }
    }
}
