using System.Numerics;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Anomaly;

[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(TemporalAnomalySystem))]
public sealed partial class TemporalAnomalyComponent : Component
{
    [DataField] public EntProtoId PassiveField = "SunriseTemporalAnomalyField";
    [DataField] public EntProtoId AftermathField = "SunriseTemporalAnomalyAftermath";
    [DataField] public float PassiveRadius = 5f;
    [DataField] public float PassiveMoveSpeed = 0.80f;
    [DataField] public float PassiveProjectileSpeed = 0.75f;
    [DataField] public Vector2 PulseRadius = new(10f, 15f);
    [DataField] public Vector2 PulseSeconds = new(5f, 10f);
    [DataField] public Vector2 PulseMoveSpeed = new(0.75f, 0.55f);
    [DataField] public Vector2 PulseProjectileSpeed = new(0.60f, 0.35f);
    [DataField] public TimeSpan PulseGrowDuration = TimeSpan.FromSeconds(1.5);
    [DataField] public TimeSpan PulseShrinkDuration = TimeSpan.FromSeconds(1.5);
    [DataField] public Vector2 AftermathRadius = new(40f, 50f);
    [DataField] public Vector2 AftermathSeconds = new(60f, 180f);
    [DataField] public Vector2 AftermathMoveSpeed = new(0.45f, 0.30f);
    [DataField] public Vector2 AftermathProjectileSpeed = new(0.25f, 0.10f);
    [DataField] public TimeSpan AftermathShrinkDuration = TimeSpan.FromSeconds(10);

    internal EntityUid? Field;
    internal TemporalAnomalyPhase Phase;
    [AutoPausedField] internal TimeSpan PhaseEnd;
    internal float CollapsePower;
}

internal enum TemporalAnomalyPhase : byte
{
    Passive,
    Pulse,
    Returning,
    Collapsing,
    Ended,
}
