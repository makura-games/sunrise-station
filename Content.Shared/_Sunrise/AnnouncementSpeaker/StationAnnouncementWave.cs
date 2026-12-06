using System.Buffers.Binary;
using System.IO;

namespace Content.Shared._Sunrise.AnnouncementSpeaker;

/// <summary>
/// Заголовок и данные PCM WAV, доступные на сервере и в клиентской песочнице.
/// </summary>
public static class StationAnnouncementWave
{
    // Сигнатуры FourCC в little-endian: UTF-8-литералы создают IL, несовместимый с проверкой песочницы.
    private const uint RiffId = 0x46464952;
    private const uint WaveId = 0x45564157;
    private const uint FmtId = 0x20746d66;
    private const uint DataId = 0x61746164;

    public readonly record struct WaveHeader(
        int Channels,
        int SampleRate,
        int BitsPerSample,
        int DataSize,
        bool FmtAtStart);

    /// <summary>
    /// Проверяет, имеет ли буфер сигнатуру RIFF/WAVE.
    /// </summary>
    public static bool IsWav(byte[] data)
    {
        return data.Length >= 12 &&
               BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0, 4)) == RiffId &&
               BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8, 4)) == WaveId;
    }

    /// <summary>
    /// Читает параметры PCM WAV и проверяет, что чанк <c>fmt </c> идёт сразу после <c>WAVE</c>.
    /// </summary>
    public static WaveHeader ReadWaveHeader(BinaryReader reader)
    {
        reader.BaseStream.Position = 12;
        var channels = 0;
        var rate = 0;
        var bits = 0;
        var isFirstChunk = true;
        var fmtAtStart = false;

        while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
        {
            var id = reader.ReadUInt32();
            var size = reader.ReadUInt32();
            var dataEnd = reader.BaseStream.Position + size;
            if (dataEnd > reader.BaseStream.Length)
                throw new InvalidDataException("Truncated WAV chunk.");

            // Допускаем нечётный финальный чанк data без хвостового pad-байта в конце файла.
            var next = Math.Min(reader.BaseStream.Length, dataEnd + (size & 1));

            if (id == FmtId && size >= 16)
            {
                if (isFirstChunk)
                    fmtAtStart = true;

                if (reader.ReadUInt16() != 1)
                    throw new InvalidDataException("Only PCM WAV is supported.");

                channels = reader.ReadUInt16();
                rate = reader.ReadInt32();
                reader.ReadInt32();
                reader.ReadUInt16();
                bits = reader.ReadUInt16();
            }
            else if (id == DataId && channels > 0 && rate > 0 && bits is 8 or 16)
            {
                return new WaveHeader(channels, rate, bits, checked((int) size), fmtAtStart);
            }

            isFirstChunk = false;
            reader.BaseStream.Position = next;
        }

        throw new InvalidDataException("Missing PCM WAV format or data chunk.");
    }

    /// <summary>
    /// Возвращает длительность PCM WAV по заголовку.
    /// </summary>
    public static TimeSpan GetDuration(byte[] data)
    {
        using var stream = new MemoryStream(data);
        using var wave = new BinaryReader(stream);
        var header = ReadWaveHeader(wave);
        return TimeSpan.FromSeconds(header.DataSize / (double) (header.SampleRate * header.Channels * (header.BitsPerSample / 8)));
    }

    /// <summary>
    /// Декодирует 8-битный или 16-битный PCM WAV и сводит каналы в моно.
    /// </summary>
    public static (short[] Samples, int SampleRate) DecodeMono(byte[] data)
    {
        using var stream = new MemoryStream(data);
        using var wave = new BinaryReader(stream);
        var header = ReadWaveHeader(wave);
        var samples = new short[header.DataSize / (header.Channels * (header.BitsPerSample / 8))];

        for (var i = 0; i < samples.Length; i++)
        {
            var sum = 0;
            for (var channel = 0; channel < header.Channels; channel++)
                sum += header.BitsPerSample == 16 ? wave.ReadInt16() : (wave.ReadByte() - 128) << 8;

            samples[i] = (short) (sum / header.Channels);
        }

        return (samples, header.SampleRate);
    }

    /// <summary>
    /// Собирает канонический 16-битный моно PCM WAV с чанком <c>fmt </c> сразу после <c>WAVE</c>.
    /// </summary>
    public static byte[] EncodeMonoWave(short[] samples, int sampleRate)
    {
        var size = checked(samples.Length * sizeof(short));
        var output = new byte[checked(44 + size)];
        var span = output.AsSpan();

        BinaryPrimitives.WriteUInt32LittleEndian(span[..4], RiffId);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..8], checked(36 + size));
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..12], WaveId);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..16], FmtId);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..20], 16);
        BinaryPrimitives.WriteUInt16LittleEndian(span[20..22], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(span[22..24], 1);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..28], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..32], checked(sampleRate * sizeof(short)));
        BinaryPrimitives.WriteUInt16LittleEndian(span[32..34], sizeof(short));
        BinaryPrimitives.WriteUInt16LittleEndian(span[34..36], 16);
        BinaryPrimitives.WriteUInt32LittleEndian(span[36..40], DataId);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..44], size);

        var dataSpan = span[44..];
        for (var i = 0; i < samples.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(dataSpan.Slice(i * sizeof(short), sizeof(short)), samples[i]);

        return output;
    }
}
