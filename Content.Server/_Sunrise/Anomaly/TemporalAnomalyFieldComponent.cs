using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Anomaly;

[RegisterComponent]
[Access(typeof(TemporalAnomalySystem))]
public sealed partial class TemporalAnomalyFieldComponent : Component
{
    internal readonly HashSet<ICommonSession> Viewers = new();
    internal readonly Dictionary<EntityUid, TemporalAnomalySnapshot> RecallSnapshots = new();
    internal readonly HashSet<EntityUid> RecallSeen = new();
    internal readonly Dictionary<EntityUid, EntityCoordinates> RecallSpawnedPuddles = new();
    internal bool RecallActive;
    internal bool RecallShrinking;
    internal float RecallMinimumRadius;
    internal float StaticCaptureRadius;
    internal MapCoordinates LastStaticCaptureCenter;
    internal EntityCoordinates LastStaticCaptureCoords;
}
