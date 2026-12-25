using Content.Shared.CCVar;
using Robust.Client.Audio.Midi;
using Robust.Shared.Audio.Midi;

// ReSharper disable once CheckNamespace
namespace Content.Client.Instruments;

public sealed partial class InstrumentSystem
{
    // Учитываем отправку по всему клиенту, как и сервер по аккаунту.
    private readonly Queue<(TimeSpan Time, int Count)> _sentMidi = new();
    private int _sentMidiEvents;
    private TimeSpan _nextMidiBatch;

    /// <summary>Лимит сетевых пакетов MIDI за секунду.</summary>
    public int MaxMidiBatchesPerSecond { get; private set; }

    private void InitializeMidiAbuseCVars()
    {
        Subs.CVar(_cfg, CCVars.MaxMidiBatchesPerSecond, obj => MaxMidiBatchesPerSecond = obj, true);
    }

    private static void SubscribeMidiBuffer(InstrumentComponent instrument, IMidiRenderer renderer)
    {
        renderer.OnMidiEvent += ev =>
        {
            if (renderer != instrument.Renderer)
                return;

            // Обновление тембра в движке порождает команды для всех каналов.
            // На инструментах с фиксированным тембром слушатели их игнорируют.
            if (!instrument.AllowProgramChange &&
                (ev.MidiCommand == RobustMidiCommand.ProgramChange ||
                 ev is { MidiCommand: RobustMidiCommand.ControlChange, Control: 0 }))
                return;

            instrument.MidiEventBuffer.Add(ev);
        };
    }

    private int GetMidiSendBudget(TimeSpan now)
    {
        if (MaxMidiBatchesPerSecond <= 0 || now < _nextMidiBatch)
            return 0;

        // Запас на неравномерную доставку пакетов.
        var cutoff = now - TimeSpan.FromMilliseconds(1100);
        while (_sentMidi.TryPeek(out var batch) && batch.Time <= cutoff)
            _sentMidiEvents -= _sentMidi.Dequeue().Count;

        return Math.Min(MaxMidiEventsPerBatch, MaxMidiEventsPerSecond - _sentMidiEvents);
    }

    private void RecordMidiBatch(TimeSpan now, int count)
    {
        _sentMidi.Enqueue((now, count));
        _sentMidiEvents += count;
        _nextMidiBatch = now.Add(TimeSpan.FromSeconds(1.1 / MaxMidiBatchesPerSecond));
    }
}
