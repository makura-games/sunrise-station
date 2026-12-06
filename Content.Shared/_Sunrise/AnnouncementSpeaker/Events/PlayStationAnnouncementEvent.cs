using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.AnnouncementSpeaker.Events;

/// <summary>
/// Позиция динамика относительно грида сохраняет привязку звука при движении шаттла.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct StationAnnouncementSource(
    NetEntity Speaker,
    NetCoordinates Coordinates,
    float VolumeModifier,
    float Range);

/// <summary>
/// Единая последовательность сигнала и речи. Список включает динамики вне текущей слышимости.
/// </summary>
[Serializable, NetSerializable]
public sealed class PlayStationAnnouncementEvent(
    int id,
    List<StationAnnouncementSource> speakers,
    byte[]? speech,
    ResolvedSoundSpecifier? signal,
    AudioParams signalParams,
    NetEntity? station = null) : EntityEventArgs
{
    public int Id { get; } = id;
    public List<StationAnnouncementSource> Speakers { get; } = speakers;
    public byte[]? Speech { get; } = speech;
    public ResolvedSoundSpecifier? Signal { get; } = signal;
    public AudioParams SignalParams { get; } = signalParams;
    public NetEntity? Station { get; } = station;
}

/// <summary>
/// Изменение питания, состава или настроек динамиков без повторной пересылки записи.
/// </summary>
[Serializable, NetSerializable]
public sealed class UpdateStationAnnouncementSpeakersEvent(int id, List<StationAnnouncementSource> speakers) : EntityEventArgs
{
    public int Id { get; } = id;
    public List<StationAnnouncementSource> Speakers { get; } = speakers;
}
