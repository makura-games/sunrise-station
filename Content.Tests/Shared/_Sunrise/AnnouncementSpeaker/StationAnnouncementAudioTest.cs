using System;
using System.IO;
using Content.Shared._Sunrise.AnnouncementSpeaker;
using Content.Server._Sunrise.AnnouncementSpeaker;
using NUnit.Framework;
using Robust.Shared.Audio;

namespace Content.Tests.Shared._Sunrise.AnnouncementSpeaker;

[TestFixture]
public sealed class StationAnnouncementAudioTest
{
    [Test]
    public void SignalDurationAccountsForOffsetAndPitch()
    {
        var parameters = AudioParams.Default.WithPlayOffset(1f).WithPitchScale(2f);
        Assert.That(StationAnnouncementAudio.GetPlaybackDuration(TimeSpan.FromSeconds(5), parameters), Is.EqualTo(TimeSpan.FromSeconds(2)));
        Assert.That(StationAnnouncementAudio.GetPlaybackDuration(TimeSpan.FromSeconds(0.5), parameters), Is.EqualTo(TimeSpan.Zero));
    }

    [Test]
    public void WaveChunksAndStereoAreDecodedWithoutIncreasingVolume()
    {
        var data = CreateWave(8000);
        var (samples, rate) = StationAnnouncementAudioLoader.DecodeMono(data);
        Assert.Multiple(() =>
        {
            Assert.That(rate, Is.EqualTo(8000));
            Assert.That(samples, Is.EqualTo(new short[] { 0, 16384 }));
            var converted = StationAnnouncementAudioLoader.PrepareMono(data);
            Assert.That(StationAnnouncementAudioLoader.DecodeMono(converted).Samples, Is.EqualTo(samples));
            Assert.That(StationAnnouncementAudioLoader.GetDuration(data).TotalSeconds, Is.EqualTo(2d / 8000).Within(0.0000001));
        });
    }

    [Test]
    public void InvalidWaveFormatIsRejected()
    {
        Assert.Throws<InvalidDataException>(() => StationAnnouncementAudioLoader.GetDuration(CreateWave(0)));
    }

    [Test]
    public void VorbisDurationMatchesDecodedSamples()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        string path;
        do
        {
            path = Path.Combine(directory.FullName, "Resources", "Audio", "_Sunrise", "Announcements", "announce_dig.ogg");
            if (File.Exists(path))
                break;
            directory = directory.Parent;
        } while (directory != null);
        Assert.That(File.Exists(path), Is.True, "Announcement audio fixture must be available in the checkout.");

        var data = File.ReadAllBytes(path);
        var (samples, rate) = StationAnnouncementAudioLoader.DecodeMono(data);
        var duration = StationAnnouncementAudioLoader.GetDuration(data).TotalSeconds;
        Assert.Multiple(() =>
        {
            Assert.That(duration, Is.EqualTo(1.661678).Within(0.00001));
            Assert.That(samples.Length / (double) rate, Is.EqualTo(duration).Within(1d / rate));
            Assert.That(Array.Exists(samples, sample => sample != 0), Is.True);
            Assert.That(StationAnnouncementAudioLoader.PrepareMono(data), Is.SameAs(data));
        });
    }

    private static byte[] CreateWave(int sampleRate)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(0);
        writer.Write("WAVE"u8);
        writer.Write("JUNK"u8);
        writer.Write(1);
        writer.Write((byte) 0);
        writer.Write((byte) 0);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((ushort) 1);
        writer.Write((ushort) 2);
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((ushort) 2);
        writer.Write((ushort) 8);
        writer.Write("data"u8);
        writer.Write(4);
        writer.Write(new byte[] { 255, 1, 192, 192 });
        return stream.ToArray();
    }

    [Test]
    public void MonoWaveWithLeadingJunkRebuildsFmtAtStart()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(0);
        writer.Write("WAVE"u8);
        writer.Write("JUNK"u8);
        writer.Write(2);
        writer.Write((ushort) 0);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((ushort) 1);
        writer.Write((ushort) 1);
        writer.Write(8000);
        writer.Write(16000);
        writer.Write((ushort) 2);
        writer.Write((ushort) 16);
        writer.Write("data"u8);
        writer.Write(4);
        writer.Write((short) 123);
        writer.Write((short) -456);
        var data = stream.ToArray();

        var converted = StationAnnouncementAudioLoader.PrepareMono(data);
        Assert.Multiple(() =>
        {
            Assert.That(converted, Is.Not.SameAs(data));
            Assert.That(converted.AsSpan(12, 4).SequenceEqual("fmt "u8), Is.True);
            using var checkStream = new MemoryStream(converted);
            using var checkReader = new BinaryReader(checkStream);
            Assert.That(StationAnnouncementWave.ReadWaveHeader(checkReader).FmtAtStart, Is.True);
            Assert.That(StationAnnouncementWave.DecodeMono(converted).Samples, Is.EqualTo(new short[] { 123, -456 }));
        });
    }

    [Test]
    public void OddLengthEightBitWaveWithoutTrailingPadIsAccepted()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(39);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((ushort) 1);
        writer.Write((ushort) 1);
        writer.Write(8000);
        writer.Write(8000);
        writer.Write((ushort) 1);
        writer.Write((ushort) 8);
        writer.Write("data"u8);
        writer.Write(3);
        writer.Write(new byte[] { 128, 129, 127 });
        var data = stream.ToArray();

        var (samples, rate) = StationAnnouncementWave.DecodeMono(data);
        Assert.Multiple(() =>
        {
            Assert.That(rate, Is.EqualTo(8000));
            Assert.That(samples, Is.EqualTo(new short[] { 0, 256, -256 }));
            Assert.That(StationAnnouncementWave.GetDuration(data).TotalSeconds, Is.EqualTo(3d / 8000).Within(0.0000001));
            var normalized = StationAnnouncementAudioLoader.PrepareMono(data);
            Assert.That(StationAnnouncementWave.DecodeMono(normalized).Samples, Is.EqualTo(samples));
        });
    }

    [Test]
    public void QueueDurationWaitsForFullSignalAndSkipsPauseWithoutSpeech()
    {
        var shortSignal = TimeSpan.FromSeconds(1.66);
        var longSignal = TimeSpan.FromSeconds(38);
        var speech = TimeSpan.FromSeconds(6);
        Assert.Multiple(() =>
        {
            Assert.That(StationAnnouncementAudio.GetSpeechStart(shortSignal), Is.EqualTo(shortSignal + StationAnnouncementAudio.SignalPause));
            Assert.That(StationAnnouncementAudio.GetSpeechStart(longSignal), Is.EqualTo(longSignal + StationAnnouncementAudio.SignalPause));
            Assert.That(StationAnnouncementAudio.GetQueueDuration(shortSignal, speech), Is.EqualTo(shortSignal + StationAnnouncementAudio.SignalPause + speech));
            Assert.That(StationAnnouncementAudio.GetQueueDuration(longSignal, speech), Is.EqualTo(longSignal + StationAnnouncementAudio.SignalPause + speech));
            Assert.That(StationAnnouncementAudio.GetQueueDuration(longSignal, TimeSpan.Zero), Is.EqualTo(longSignal));
            Assert.That(StationAnnouncementAudio.GetQueueDuration(TimeSpan.Zero, TimeSpan.Zero), Is.EqualTo(TimeSpan.Zero));
        });
    }
}
