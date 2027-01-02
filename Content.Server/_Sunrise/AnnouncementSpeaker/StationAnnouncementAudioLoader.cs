using System.IO;
using Content.Shared._Sunrise.AnnouncementSpeaker;
using NVorbis;

namespace Content.Server._Sunrise.AnnouncementSpeaker;

/// <summary>
/// Чтение длительности и монофонических сэмплов без оценки по размеру сжатого файла.
/// </summary>
internal static class StationAnnouncementAudioLoader
{
    public static byte[] PrepareMono(byte[] data)
    {
        if (!StationAnnouncementWave.IsWav(data))
        {
            using var input = new MemoryStream(data);
            using var reader = new VorbisReader(input, false);
            reader.Initialize();
            if (reader.Channels == 1)
                return data;
        }
        else
        {
            using var input = new MemoryStream(data);
            using var reader = new BinaryReader(input);
            var header = StationAnnouncementWave.ReadWaveHeader(reader);
            // RobustToolbox AudioLoaderWav требует, чтобы чанк fmt шёл сразу после WAVE.
            if (header.Channels == 1 && header.FmtAtStart)
                return data;
        }

        var (samples, rate) = DecodeMono(data);
        return StationAnnouncementWave.EncodeMonoWave(samples, rate);
    }

    public static TimeSpan GetDuration(byte[] data)
    {
        if (StationAnnouncementWave.IsWav(data))
            return StationAnnouncementWave.GetDuration(data);

        using var stream = new MemoryStream(data);
        using var reader = new VorbisReader(stream, false);
        reader.Initialize();
        return reader.TotalTime;
    }

    public static (short[] Samples, int SampleRate) DecodeMono(byte[] data)
    {
        if (StationAnnouncementWave.IsWav(data))
            return StationAnnouncementWave.DecodeMono(data);

        using var stream = new MemoryStream(data);
        using var reader = new VorbisReader(stream, false);
        reader.Initialize();
        var mono = new short[checked((int) reader.TotalSamples)];
        var buffer = new float[4096 * reader.Channels];
        var written = 0;
        while (written < mono.Length)
        {
            // В используемом VorbisPizza ReadSamples возвращает число кадров, а не значений каналов.
            var frames = reader.ReadSamples(buffer.AsSpan(0, Math.Min(4096, mono.Length - written) * reader.Channels));
            if (frames == 0)
                break;

            for (var frame = 0; frame < frames; frame++)
            {
                var sum = 0f;
                for (var channel = 0; channel < reader.Channels; channel++)
                    sum += buffer[frame * reader.Channels + channel];

                mono[written++] = (short) Math.Clamp(sum / reader.Channels * short.MaxValue, short.MinValue, short.MaxValue);
            }
        }

        return (written == mono.Length ? mono : mono[..written], reader.SampleRate);
    }
}
