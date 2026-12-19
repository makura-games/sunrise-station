using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Effects;

/// <summary>Подтверждённый сервером фронт управляемой волны.</summary>
[Serializable, NetSerializable]
public sealed class SunriseExpandingWaveProgressEvent(
    uint waveId, MapId mapId, uint sequence, float completedRadius, float nextRadius, TimeSpan serverTime) : EntityEventArgs
{
    public readonly uint WaveId = waveId;
    public readonly MapId MapId = mapId;
    public readonly uint Sequence = sequence;
    public readonly float CompletedRadius = completedRadius;
    public readonly float NextRadius = nextRadius;
    public readonly TimeSpan ServerTime = serverTime;
}

/// <summary>Запрашивает снимок волн текущей карты управляемого тела.</summary>
[Serializable, NetSerializable]
public sealed class SunriseExpandingWaveSnapshotRequestEvent : EntityEventArgs;
