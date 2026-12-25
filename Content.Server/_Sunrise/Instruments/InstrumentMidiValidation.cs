using Robust.Shared.Audio.Midi;

// ReSharper disable once CheckNamespace
namespace Content.Server.Instruments;

internal static class InstrumentMidiValidation
{
    internal static bool IsValidChannel(int channel)
    {
        return channel >= 0 && channel < RobustMidiEvent.MaxChannels;
    }

    internal static bool IsValidEvent(RobustMidiEvent midiEvent)
    {
        return midiEvent.MidiCommand switch
        {
            RobustMidiCommand.NoteOff => IsSevenBit(midiEvent.Key) && IsSevenBit(midiEvent.Velocity),
            RobustMidiCommand.NoteOn => IsSevenBit(midiEvent.Key) && IsSevenBit(midiEvent.Velocity),
            RobustMidiCommand.AfterTouch => IsSevenBit(midiEvent.Key) && IsSevenBit(midiEvent.Value),
            RobustMidiCommand.ControlChange => IsSevenBit(midiEvent.Control) && IsSevenBit(midiEvent.Value),
            RobustMidiCommand.ProgramChange => IsSevenBit(midiEvent.Program) && midiEvent.Data2 == 0,
            RobustMidiCommand.ChannelPressure => IsSevenBit(midiEvent.Pressure) && IsSevenBit(midiEvent.Value),
            RobustMidiCommand.PitchBend => midiEvent.Pitch <= 0x3FFF,
            RobustMidiCommand.SystemMessage => IsValidSystemMessage(midiEvent),
            _ => false
        };
    }

    private static bool IsValidSystemMessage(RobustMidiEvent midiEvent)
    {
        if (midiEvent.Data2 != 0)
            return false;

        return midiEvent.Data1 switch
        {
            0x0B => true,
            0x00 => midiEvent.Status == 0xFF,
            _ => false
        };
    }

    private static bool IsSevenBit(int value)
    {
        return value is >= 0 and <= 0x7F;
    }
}
