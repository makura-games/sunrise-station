using Robust.Shared.Player;

namespace Content.Server._Sunrise.Anomaly;

[RegisterComponent]
[Access(typeof(TemporalAnomalySystem))]
public sealed partial class TemporalAnomalyFieldComponent : Component
{
    internal readonly HashSet<ICommonSession> Viewers = new();
}
