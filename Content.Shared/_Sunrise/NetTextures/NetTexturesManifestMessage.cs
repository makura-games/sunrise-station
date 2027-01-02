using System.IO;
using System.Text;
using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.NetTextures;

/// <summary>
/// Запись одного статического файла NetTextures в серверном манифесте хешей.
/// </summary>
public readonly record struct NetTextureManifestEntry(string RelativePath, int Length, byte[] Hash);

/// <summary>
/// Пакет статического манифеста NetTextures, отправляемый сервером клиенту при подключении
/// для проверки локального дискового кэша без повторного скачивания файлов.
/// </summary>
public sealed class NetTexturesManifestMessage : NetMessage
{
    public override MsgGroups MsgGroup => MsgGroups.String;

    public bool Reset { get; set; }
    public bool IsComplete { get; set; }
    public NetTextureManifestEntry[] Entries { get; set; } = [];

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        Reset = buffer.ReadBoolean();
        IsComplete = buffer.ReadBoolean();

        var count = buffer.ReadInt32();
        if (count < 0 || count > NetTextureConstants.MaxManifestChunkEntries)
        {
            throw new InvalidDataException(
                $"NetTextures manifest entry count {count} is outside 0..{NetTextureConstants.MaxManifestChunkEntries}.");
        }

        if (count == 0)
        {
            Entries = [];
            return;
        }

        var entries = new NetTextureManifestEntry[count];
        for (var i = 0; i < count; i++)
        {
            var path = buffer.ReadString();
            if (Encoding.UTF8.GetByteCount(path) > NetTextureConstants.MaxTransferPathLength)
                throw new InvalidDataException($"NetTextures manifest path exceeds limit: {path.Length}");

            var length = buffer.ReadInt32();
            if (length < 0 || (uint) length > NetTextureConstants.MaxTransferFileSize)
                throw new InvalidDataException($"NetTextures manifest file length {length} is out of bounds.");

            var hash = buffer.ReadBytes(NetTextureConstants.HashByteLength);
            entries[i] = new NetTextureManifestEntry(path, length, hash);
        }

        Entries = entries;
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        buffer.Write(Reset);
        buffer.Write(IsComplete);
        buffer.Write(Entries.Length);

        foreach (var entry in Entries)
        {
            buffer.Write(entry.RelativePath);
            buffer.Write(entry.Length);
            buffer.Write(entry.Hash);
        }
    }
}
