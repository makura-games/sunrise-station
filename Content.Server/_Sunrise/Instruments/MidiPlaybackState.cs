using Robust.Shared.Audio.Midi;

// ReSharper disable once CheckNamespace
namespace Content.Server.Instruments;

/// <summary>
/// Состояние одного воспроизведения. При отклонении пакета инструмент останавливается
/// и вся последовательность сбрасывается до следующего запуска.
/// </summary>
internal sealed class MidiPlaybackState(TimeSpan started)
{
    private const int Keys = 128;
    private const int MaxVoices = 96;
    private const int MaxNotesPerTick = 16;
    private const int MaxChordSize = 32;
    private const int TickTolerance = 10;
    private const int MaxLead = 2000;
    private readonly byte[] _pressed = new byte[RobustMidiEvent.MaxChannels * Keys];
    private readonly bool[] _sustain = new bool[RobustMidiEvent.MaxChannels];
    private readonly int[] _held = new int[RobustMidiEvent.MaxChannels];
    private readonly (uint Tick, int Count)[] _chords = new (uint, int)[TickTolerance + 1];
    private uint _latestTick;
    private long _originMs = (long) started.TotalMilliseconds;

    internal int Voices { get; private set; }
    internal bool ChordOverflow { get; private set; }

    internal MidiViolation Apply(ReadOnlySpan<RobustMidiEvent> events, TimeSpan now)
    {
        var flags = MidiViolation.None;
        var nowMs = (long) now.TotalMilliseconds;
        foreach (var ev in events)
        {
            // Секвенсор отсчитывает миллисекунды от создания рендерера.
            // Уточняем начало по минимальной задержке, не накапливая допуск от пакета к пакету.
            var origin = nowMs - ev.Tick;
            if (origin < _originMs - MaxLead || (long) ev.Tick + TickTolerance < _latestTick)
                return flags | MidiViolation.InvalidTick;

            _originMs = Math.Max(_originMs, origin);
            _latestTick = Math.Max(_latestTick, ev.Tick);
            var channel = ev.Channel;
            switch (ev.MidiCommand)
            {
                case RobustMidiCommand.NoteOn when ev.Velocity > 0:
                    ref var chord = ref _chords[ev.Tick % _chords.Length];
                    if (chord.Tick != ev.Tick)
                        chord = (ev.Tick, 0);
                    if (++chord.Count > MaxNotesPerTick)
                        flags |= MidiViolation.SameTick;
                    if (chord.Count > MaxChordSize)
                        ChordOverflow = true;

                    if (++Voices > MaxVoices)
                        return flags | MidiViolation.Polyphony;

                    _pressed[channel * Keys + ev.Key]++;
                    break;

                case RobustMidiCommand.NoteOn:
                case RobustMidiCommand.NoteOff:
                    ref var key = ref _pressed[channel * Keys + ev.Key];
                    if (key == 0)
                        break;

                    key--;
                    if (_sustain[channel])
                        _held[channel]++;
                    else
                        Voices--;
                    break;

                case RobustMidiCommand.ControlChange when ev.Control is 64 or 121:
                    _sustain[channel] = ev.Control == 64 && ev.Value >= 64;
                    if (!_sustain[channel])
                    {
                        Voices -= _held[channel];
                        _held[channel] = 0;
                    }
                    break;

                case RobustMidiCommand.ControlChange when ev.Control is 120 or 123:
                case RobustMidiCommand.SystemMessage when ev.Control == 0x0B:
                    ClearChannel(channel);
                    break;

                case RobustMidiCommand.SystemMessage:
                    // Сброс синтезатора не меняет часы секвенсора.
                    Array.Clear(_pressed);
                    Array.Clear(_sustain);
                    Array.Clear(_held);
                    Voices = 0;
                    break;
            }
        }

        return flags;
    }

    internal void ClearChannel(int channel)
    {
        var notes = _pressed.AsSpan(channel * Keys, Keys);
        foreach (var count in notes)
            Voices -= count;

        notes.Clear();
        Voices -= _held[channel];
        _held[channel] = 0;
    }
}
