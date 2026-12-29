using Robust.Shared.Audio.Midi;

// ReSharper disable once CheckNamespace
namespace Content.Client.Instruments;

public sealed partial class InstrumentSystem
{
    /// <summary>
    /// Проверяет, стоит ли создавать синтезатор ради пришедших событий.
    /// Создание синхронно загружает SoundFont, поэтому сброс и заглушение нот не должны его вызывать.
    /// </summary>
    private static bool ShouldCreateRenderer(InstrumentComponent instrument, RobustMidiEvent[] midiEvents)
    {
        if (!instrument.Playing || instrument.SequenceStartTick != 0)
            return false;

        foreach (var midiEvent in midiEvents)
        {
            if (midiEvent.MidiCommand != RobustMidiCommand.SystemMessage)
                return true;
        }

        return false;
    }
}
