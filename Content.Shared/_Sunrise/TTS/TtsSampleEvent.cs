using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.TTS;

[Serializable, NetSerializable]
public enum TtsSampleSource : byte
{
    Voice,
    Radio,
    Announcement,
    Character,
}

[Serializable, NetSerializable]
public sealed class RequestTtsSampleEvent(uint id, TtsSampleSource source, string voiceId) : EntityEventArgs
{
    public const int CooldownSeconds = 3;

    public uint Id { get; } = id;
    public TtsSampleSource Source { get; } = source;
    public string VoiceId { get; } = voiceId;
}

[Serializable, NetSerializable]
public sealed class TtsSampleEvent(uint id, byte[] data) : EntityEventArgs
{
    public uint Id { get; } = id;
    public byte[] Data { get; } = data;
}
