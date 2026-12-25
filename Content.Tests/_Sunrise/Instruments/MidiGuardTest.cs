using System;
using System.IO;
using System.Linq;
using Content.Server.Instruments;
using Content.Shared.Instruments;
using NUnit.Framework;
using Robust.Shared.Audio.Midi;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;

namespace Content.Tests._Sunrise.Instruments;

[TestFixture]
public sealed class MidiGuardTest
{
    private static readonly TimeSpan Start = TimeSpan.Zero;
    private static readonly RobustMidiEvent Off = RobustMidiEvent.NoteOff(0, 60, 0);
    private static readonly RobustMidiEvent On = RobustMidiEvent.NoteOn(0, 60, 100, 0);

    private static MidiViolation Record(MidiAccountState account, RobustMidiEvent ev, int count,
        int milliseconds = 0, int instrument = 1, int limit = MidiEventBatch.Capacity)
    {
        var msg = new InstrumentMidiEventEvent(new NetEntity(instrument), Enumerable.Repeat(ev, count).ToArray());
        return account.RecordBatch(msg, TimeSpan.FromMilliseconds(milliseconds), limit, 300, 60, out _);
    }

    [Test]
    public void NetworkRoundTripPreservesAllBatchSizes()
    {
        var serializer = new NetSerializer.Serializer(new[] { typeof(InstrumentMidiEventEvent) });
        for (var count = 0; count <= MidiEventBatch.Capacity; count++)
        {
            var events = Enumerable.Range(0, count).Select(i => new RobustMidiEvent(Off, (uint) i)).ToArray();
            var msg = new InstrumentMidiEventEvent(new NetEntity(7), events);
            using var stream = new MemoryStream();
            serializer.Serialize(stream, msg);
            stream.Position = 0;
            var copy = (InstrumentMidiEventEvent) serializer.Deserialize(stream);
            Assert.That(copy.Uid, Is.EqualTo(msg.Uid));
            Assert.That(copy.EventCount, Is.EqualTo(count));
            Assert.That(copy.MidiEvent, Is.EqualTo(events));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => new MidiEventBatch(new RobustMidiEvent[97]));
    }

    [Test]
    public void RejectsEmptyOversizedAndPartlyInvalidBatches()
    {
        var account = new MidiAccountState();
        Assert.That(Record(account, Off, 0), Is.EqualTo(MidiViolation.PacketSize));
        Assert.That(Record(account, Off, 81, limit: 80), Is.EqualTo(MidiViolation.PacketSize));
        var msg = new InstrumentMidiEventEvent(new NetEntity(1), [On, RobustMidiEvent.NoteOff(0, 128, 0), Off]);
        Assert.That(account.RecordBatch(msg, Start, 96, 300, 60, out _), Is.EqualTo(MidiViolation.InvalidData));
    }

    [Test]
    public void SlidingWindowIncludesAllInstrumentsAndReleasesOnlyExpiredBatches()
    {
        var account = new MidiAccountState();
        Assert.That(Record(account, Off, 1), Is.EqualTo(MidiViolation.None));
        for (var i = 0; i < 3; i++)
            Assert.That(Record(account, Off, 96, 900, i + 1), Is.EqualTo(MidiViolation.None));

        Assert.That(Record(account, Off, 12, 1000), Is.EqualTo(MidiViolation.None));
        Assert.That(Record(account, Off, 1, 1001, 4), Is.EqualTo(MidiViolation.EventRate));
        Assert.That(Record(account, Off, 1, 1900), Is.EqualTo(MidiViolation.None));
    }

    [Test]
    public void PacketRateDoesNotBecomeAWarningOnItsOwn()
    {
        var account = new MidiAccountState();
        for (var i = 0; i < 60; i++)
            Assert.That(Record(account, Off, 1), Is.EqualTo(MidiViolation.None));

        var flags = Record(account, Off, 1);
        Assert.That(flags, Is.EqualTo(MidiViolation.PacketRate));
        Assert.That(account.TryWarn(flags, Start), Is.False);
        Assert.That(Record(account, Off, 1, 1000), Is.EqualTo(MidiViolation.None));
    }

    [Test]
    public void RateIncludesRejectedPacketsWithinTheSameWindow()
    {
        var account = new MidiAccountState();
        for (var i = 0; i < 60; i++)
            Record(account, Off, 5);

        Assert.That(Record(account, Off, 1), Is.EqualTo(MidiViolation.PacketRate | MidiViolation.EventRate));
        Assert.That(Record(account, Off, 1, 1000), Is.EqualTo(MidiViolation.None));
    }

    [Test]
    public void ChannelRangeAndChannelResetAreIndependent()
    {
        Assert.That(InstrumentMidiValidation.IsValidChannel(-1), Is.False);
        Assert.That(InstrumentMidiValidation.IsValidChannel(15), Is.True);
        Assert.That(InstrumentMidiValidation.IsValidChannel(16), Is.False);
        var stream = new MidiPlaybackState(Start);
        stream.Apply([On, RobustMidiEvent.NoteOn(15, 127, 127, 0)], Start);
        stream.ClearChannel(0);
        Assert.That(stream.Voices, Is.EqualTo(1));
        stream.ClearChannel(15);
        Assert.That(stream.Voices, Is.Zero);
    }

    [Test]
    public void CommandBudgetsAreIndependentAndExpire()
    {
        var account = new MidiAccountState();
        var program = RobustMidiEvent.ProgramChange(0, 1, 0);
        var control = RobustMidiEvent.ControlChange(0, 7, 1, 0);
        var pitch = RobustMidiEvent.PitchBend(0, 8192, 0);
        var bank = RobustMidiEvent.BankSelect(0, 1, 0);
        Assert.That(Record(account, program, 20), Is.EqualTo(MidiViolation.None));
        Assert.That(Record(account, control, 96), Is.EqualTo(MidiViolation.None));
        Assert.That(Record(account, pitch, 96), Is.EqualTo(MidiViolation.None));
        Assert.That(Record(account, bank, 32), Is.EqualTo(MidiViolation.None));
        var flags = MidiViolation.BankRate;
        Assert.That(Record(account, RobustMidiEvent.ControlChange(1, 32, 1, 0), 1), Is.EqualTo(flags));
        flags |= MidiViolation.ProgramRate;
        Assert.That(Record(account, program, 1), Is.EqualTo(flags));
        flags |= MidiViolation.ControlRate;
        Assert.That(Record(account, control, 1), Is.EqualTo(flags));
        flags |= MidiViolation.PitchRate;
        Assert.That(Record(account, pitch, 1), Is.EqualTo(flags));
        Assert.That(Record(account, pitch, 1, 1000), Is.EqualTo(MidiViolation.None));
        Assert.That(Record(account, RobustMidiEvent.SystemReset(0), 5, 1000), Is.EqualTo(MidiViolation.ResetRate));
    }

    [TestCase(0x90, 127, 127, true)]
    [TestCase(0x90, 128, 1, false)]
    [TestCase(0x80, 1, 128, false)]
    [TestCase(0xA0, 1, 128, false)]
    [TestCase(0xBF, 128, 0, false)]
    [TestCase(0xC0, 128, 0, false)]
    [TestCase(0xD0, 1, 128, false)]
    [TestCase(0xE0, 255, 63, true)]
    [TestCase(0xE0, 0, 64, false)]
    [TestCase(0xFF, 0, 0, true)]
    [TestCase(0xF0, 0, 0, false)]
    [TestCase(0xF0, 11, 0, true)]
    [TestCase(0xF0, 11, 1, false)]
    [TestCase(0, 0, 0, false)]
    public void ValidatesCommandSpecificFields(int status, int data1, int data2, bool valid)
    {
        var ev = new RobustMidiEvent((byte) status, (byte) data1, (byte) data2, 0);
        Assert.That(InstrumentMidiValidation.IsValidEvent(ev), Is.EqualTo(valid));
    }

    [Test]
    public void SameAccountKeepsWarningsBetweenSessions()
    {
        var system = new InstrumentSystem();
        var id = Guid.NewGuid();
        var account = system.GetMidiAccount(new NetUserId(id));
        account.TryWarn(MidiViolation.InvalidTick, Start);
        Assert.That(system.GetMidiAccount(new NetUserId(id)).Warnings, Is.EqualTo(1));
        Assert.That(system.GetMidiAccount(new NetUserId(Guid.NewGuid())).Warnings, Is.Zero);
    }

    [Test]
    public void LargeChordStopsWithoutWarningEvenWhenSplit()
    {
        var stream = new MidiPlaybackState(Start);
        var account = new MidiAccountState();
        stream.Apply(Enumerable.Repeat(On, 32).ToArray(), Start);
        Assert.That(stream.ChordOverflow, Is.False);
        var flags = stream.Apply([On], Start);
        Assert.That(stream.ChordOverflow, Is.True);
        Assert.That(account.TryWarn(flags, Start), Is.False);
    }

    [Test]
    public void SameTickIsOnlySupportingEvidenceAcrossBatches()
    {
        var stream = new MidiPlaybackState(Start);
        var account = new MidiAccountState();
        Assert.That(stream.Apply(Enumerable.Repeat(On, 16).ToArray(), Start), Is.EqualTo(MidiViolation.None));
        var chord = stream.Apply([On, Off, RobustMidiEvent.NoteOn(0, 60, 0, 0)], Start);
        Assert.That(chord, Is.EqualTo(MidiViolation.SameTick));
        Assert.That(account.TryWarn(chord, Start), Is.False);
        Assert.That(stream.Voices, Is.EqualTo(15));
        Assert.That(stream.Apply([new RobustMidiEvent(On, 1)], Start), Is.EqualTo(MidiViolation.None));
    }

    [Test]
    public void RepeatedKeysCountSeparatelyUntilReleased()
    {
        var stream = new MidiPlaybackState(Start);
        stream.Apply([On, On, RobustMidiEvent.NoteOn(1, 60, 1, 0), RobustMidiEvent.NoteOff(0, 61, 0)], Start);
        Assert.That(stream.Voices, Is.EqualTo(3));
        stream.Apply([Off, RobustMidiEvent.AllNotesOff(1, 0)], Start);
        Assert.That(stream.Voices, Is.EqualTo(1));
        stream.Apply([RobustMidiEvent.NoteOn(0, 60, 0, 0), Off], Start);
        Assert.That(stream.Voices, Is.Zero);
        stream.Apply([On, On, RobustMidiEvent.SystemReset(0)], Start);
        Assert.That(stream.Voices, Is.Zero);
    }

    [Test]
    public void SustainHoldsNotesUntilReleased()
    {
        var stream = new MidiPlaybackState(Start);
        stream.Apply([RobustMidiEvent.ControlChange(0, 64, 127, 0), On, Off, On], Start);
        Assert.That(stream.Voices, Is.EqualTo(2));
        stream.Apply([RobustMidiEvent.ControlChange(0, 64, 0, 0)], Start);
        Assert.That(stream.Voices, Is.EqualTo(1));
        stream.Apply([RobustMidiEvent.ControlChange(0, 123, 0, 0)], Start);
        Assert.That(stream.Voices, Is.Zero);
    }

    [Test]
    public void PolyphonyIncludesEveryChannelAndBatch()
    {
        var stream = new MidiPlaybackState(Start);
        for (byte channel = 0; channel < 16; channel++)
        {
            var ev = RobustMidiEvent.NoteOn(channel, 60, 1, channel);
            Assert.That(stream.Apply(Enumerable.Repeat(ev, 6).ToArray(), Start), Is.EqualTo(MidiViolation.None));
        }

        Assert.That(stream.Voices, Is.EqualTo(96));
        Assert.That(stream.Apply([new RobustMidiEvent(On, 16)], Start), Is.EqualTo(MidiViolation.Polyphony));
    }

    [Test]
    public void TickBoundsApplyToFirstEventAndAcrossBatchesAndResets()
    {
        var stream = new MidiPlaybackState(Start);
        Assert.That(stream.Apply([new RobustMidiEvent(Off, uint.MaxValue)], Start), Is.EqualTo(MidiViolation.InvalidTick));
        Assert.That(stream.Apply([new RobustMidiEvent(Off, 1000)], Start), Is.EqualTo(MidiViolation.None));
        Assert.That(stream.Apply([new RobustMidiEvent(Off, 2001)], Start), Is.EqualTo(MidiViolation.InvalidTick));
        Assert.That(stream.Apply([RobustMidiEvent.SystemReset(1000), Off], Start), Is.EqualTo(MidiViolation.InvalidTick));
        Assert.That(stream.Apply([new RobustMidiEvent(Off, 11000)], TimeSpan.FromSeconds(11)), Is.EqualTo(MidiViolation.None));
    }

    [Test]
    public void CountsOneWarningPerIncidentAndBansOnceAtThree()
    {
        var account = new MidiAccountState();
        Assert.That(account.TryWarn(MidiViolation.SameTick | MidiViolation.Polyphony, Start), Is.True);
        Assert.That(account.TryWarn(MidiViolation.EventRate, TimeSpan.FromMilliseconds(999)), Is.False);
        Assert.That(account.Warnings, Is.EqualTo(1));
        Assert.That(account.TryWarn(MidiViolation.InvalidData, TimeSpan.FromSeconds(1)), Is.True);
        Assert.That(account.Banned, Is.False);
        Assert.That(account.TryWarn(MidiViolation.InvalidTick, TimeSpan.FromSeconds(2)), Is.True);
        Assert.That(account.Banned, Is.True);
        Assert.That(account.TryWarn(MidiViolation.PacketSize, TimeSpan.FromSeconds(3)), Is.False);
        Assert.That(account.BanReason, Is.EqualTo("Anticheat: SoB check :(flags=4, warns=3/3)"));
    }
}
