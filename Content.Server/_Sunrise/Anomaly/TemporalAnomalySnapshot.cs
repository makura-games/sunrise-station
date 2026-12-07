using System.Numerics;
using Content.Shared.Damage;
using Content.Shared.Mobs;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Anomaly;

/// <summary>Первое состояние цели в пределах одного расширения и сжатия временной волны.</summary>
internal sealed class TemporalAnomalySnapshot
{
    public required EntityCoordinates Coordinates;
    public bool Anchored;
    public MobState? MobState;
    public DamageSpecifier? Damage;
    public float? Temperature;
    public float? BloodLevel;
    public float? Bleeding;
    public float? Hunger;
    public float? Thirst;
    public readonly Dictionary<EntProtoId, TemporalStatusSnapshot> Statuses = new();
    public readonly Dictionary<string, TemporalLegacyStatusSnapshot> LegacyStatuses = new();
}

internal readonly record struct TemporalStatusSnapshot(
    TimeSpan Duration,
    TimeSpan Delay,
    Vector2? Movement = null,
    Vector2? Friction = null);

internal readonly record struct TemporalLegacyStatusSnapshot(TimeSpan Duration, bool Refresh, string? Component);
