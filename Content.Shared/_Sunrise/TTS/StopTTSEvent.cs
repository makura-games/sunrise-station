using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.TTS;

/// <summary>
/// Останавливает озвучку группы. Идёт тем же каналом, что и записи, чтобы не обогнать свою реплику.
/// </summary>
[Serializable, NetSerializable]
// ReSharper disable once InconsistentNaming
public sealed class StopTTSEvent(TTSPlaybackGroup playbackGroup) : TtsTransferEvent
{
    public TTSPlaybackGroup PlaybackGroup { get; } = playbackGroup;
}
