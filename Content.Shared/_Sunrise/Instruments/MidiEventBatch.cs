using Robust.Shared.Audio.Midi;
using Robust.Shared.Serialization;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Instruments;

/// <summary>
/// Сетевой пакет MIDI. NetSerializer выделяет память для массива до вызова обработчика.
/// Фиксированное число необязательных блоков ограничивает чтение даже при подмене длины.
/// </summary>
[Serializable, NetSerializable]
public readonly struct MidiEventBatch
{
    private const int BlockSize = 8;
    public const int Capacity = 12 * BlockSize;

    public readonly byte Count;
    private readonly Block? _a, _b, _c, _d, _e, _f, _g, _h, _i, _j, _k, _l;

    public MidiEventBatch(ReadOnlySpan<RobustMidiEvent> events)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(events.Length, Capacity);
        Count = (byte) events.Length;
        _a = Pack(events, 0);
        _b = Pack(events, 1);
        _c = Pack(events, 2);
        _d = Pack(events, 3);
        _e = Pack(events, 4);
        _f = Pack(events, 5);
        _g = Pack(events, 6);
        _h = Pack(events, 7);
        _i = Pack(events, 8);
        _j = Pack(events, 9);
        _k = Pack(events, 10);
        _l = Pack(events, 11);
    }

    private static Block? Pack(ReadOnlySpan<RobustMidiEvent> events, int index)
    {
        var offset = index * BlockSize;
        if (offset >= events.Length)
            return null;

        var block = events[offset..];
        return new Block(block[0], At(block, 1), At(block, 2), At(block, 3),
            At(block, 4), At(block, 5), At(block, 6), At(block, 7));

        static RobustMidiEvent At(ReadOnlySpan<RobustMidiEvent> data, int i)
            => i < data.Length ? data[i] : default;
    }

    /// <summary>
    /// Возвращает пустой массив при несоответствии числа блоков заявленной длине.
    /// </summary>
    public RobustMidiEvent[] Unpack()
    {
        if (Count is 0 or > Capacity)
            return [];

        var events = new RobustMidiEvent[Count];
        var offset = 0;
        return Copy(_a) && Copy(_b) && Copy(_c) && Copy(_d) &&
               Copy(_e) && Copy(_f) && Copy(_g) && Copy(_h) &&
               Copy(_i) && Copy(_j) && Copy(_k) && Copy(_l)
            ? events
            : [];

        bool Copy(Block? value)
        {
            if (offset >= events.Length)
                return value == null;

            if (value is not { } block)
                return false;

            Write(block.A);
            Write(block.B);
            Write(block.C);
            Write(block.D);
            Write(block.E);
            Write(block.F);
            Write(block.G);
            Write(block.H);
            return true;
        }

        void Write(RobustMidiEvent ev)
        {
            if (offset < events.Length)
                events[offset++] = ev;
        }
    }

    [Serializable, NetSerializable]
    private readonly record struct Block(
        RobustMidiEvent A, RobustMidiEvent B, RobustMidiEvent C, RobustMidiEvent D,
        RobustMidiEvent E, RobustMidiEvent F, RobustMidiEvent G, RobustMidiEvent H);
}
