using System.Numerics;
using Content.Shared._Sunrise.Particles.Prototypes;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Переопределения полей <see cref="ParticleEffectPrototype"/> для одного работающего эмиттера.
/// </summary>
/// <remarks>
/// <c>null</c> означает «взять значение из прототипа». Смысл полей совпадает с одноимёнными полями прототипа;
/// поля <c>Emission*</c> соответствуют полям <see cref="ParticleEmissionShapeData"/>.
/// </remarks>
public sealed class ParticleRuntimeOverrides
{
    public ParticleRuntimeOverrides()
    {
    }

    public ParticleRuntimeOverrides(ParticleRuntimeOverrides source)
    {
        Merge(source);
    }

    /// <summary>
    /// Переносит все заданные поля из <paramref name="source"/>.
    /// </summary>
    public void Merge(ParticleRuntimeOverrides source)
    {
        StartColor = source.StartColor ?? StartColor;
        EndColor = source.EndColor ?? EndColor;
        ColorOverride = source.ColorOverride ?? ColorOverride;
        Shader = source.Shader ?? Shader;
        RenderLayer = source.RenderLayer ?? RenderLayer;
        ParticleSize = source.ParticleSize ?? ParticleSize;
        ParticleScale = source.ParticleScale ?? ParticleScale;
        SizeVariance = source.SizeVariance ?? SizeVariance;
        StretchFactor = source.StretchFactor ?? StretchFactor;
        Lifetime = source.Lifetime ?? Lifetime;
        LifetimeVariance = source.LifetimeVariance ?? LifetimeVariance;
        Speed = source.Speed ?? Speed;
        SpeedVariance = source.SpeedVariance ?? SpeedVariance;
        ConstantForce = source.ConstantForce ?? ConstantForce;
        Gravity = source.Gravity ?? Gravity;
        Drag = source.Drag ?? Drag;
        TerminalSpeed = source.TerminalSpeed ?? TerminalSpeed;
        NoiseStrength = source.NoiseStrength ?? NoiseStrength;
        NoiseFrequency = source.NoiseFrequency ?? NoiseFrequency;
        InheritVelocity = source.InheritVelocity ?? InheritVelocity;
        StartRotation = source.StartRotation ?? StartRotation;
        StartRotationVariance = source.StartRotationVariance ?? StartRotationVariance;
        RotationSpeed = source.RotationSpeed ?? RotationSpeed;
        RotationSpeedVariance = source.RotationSpeedVariance ?? RotationSpeedVariance;
        EmissionRate = source.EmissionRate ?? EmissionRate;
        MaxCount = source.MaxCount ?? MaxCount;
        Duration = source.Duration ?? Duration;
        SpreadAngle = source.SpreadAngle ?? SpreadAngle;
        EmitAngle = source.EmitAngle ?? EmitAngle;
        EmissionShape = source.EmissionShape ?? EmissionShape;
        EmissionRadius = source.EmissionRadius ?? EmissionRadius;
        EmissionBoxExtents = source.EmissionBoxExtents ?? EmissionBoxExtents;
        EmissionLineStart = source.EmissionLineStart ?? EmissionLineStart;
        EmissionLineEnd = source.EmissionLineEnd ?? EmissionLineEnd;
        EmissionTriangleLength = source.EmissionTriangleLength ?? EmissionTriangleLength;
        EmissionTriangleHalfWidth = source.EmissionTriangleHalfWidth ?? EmissionTriangleHalfWidth;
        SpawnOffset = source.SpawnOffset ?? SpawnOffset;
    }

    public Color? StartColor;
    public Color? EndColor;

    /// <summary>Оттенок, умножаемый на цвет каждой частицы.</summary>
    public Color? ColorOverride;
    public string? Shader;
    public int? RenderLayer;

    public float? ParticleSize;
    public Vector2? ParticleScale;
    public float? SizeVariance;
    public float? StretchFactor;

    public TimeSpan? Lifetime;
    public TimeSpan? LifetimeVariance;

    public float? Speed;
    public float? SpeedVariance;
    public Vector2? ConstantForce;
    public float? Gravity;
    public float? Drag;
    public float? TerminalSpeed;
    public float? NoiseStrength;
    public float? NoiseFrequency;
    public float? InheritVelocity;

    public Angle? StartRotation;
    public Angle? StartRotationVariance;
    public Angle? RotationSpeed;
    public Angle? RotationSpeedVariance;

    public float? EmissionRate;
    public int? MaxCount;
    public TimeSpan? Duration;
    public Angle? SpreadAngle;
    public Angle? EmitAngle;

    public ParticleEmissionShapeType? EmissionShape;
    public float? EmissionRadius;
    public Vector2? EmissionBoxExtents;
    public Vector2? EmissionLineStart;
    public Vector2? EmissionLineEnd;
    public float? EmissionTriangleLength;
    public float? EmissionTriangleHalfWidth;

    public Vector2? SpawnOffset;
}
