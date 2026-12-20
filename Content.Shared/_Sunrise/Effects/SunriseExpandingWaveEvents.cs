using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Effects;

/// <summary>
/// Сетевое событие запуска расширяющейся кольцевой волны на клиенте.
/// </summary>
[Serializable, NetSerializable]
public sealed class SunriseExpandingWaveEvent : EntityEventArgs
{
    public uint WaveId { get; }
    public MapId MapId { get; }
    public Vector2 Epicenter { get; }
    public float StartRadius { get; }
    public float MaxRadius { get; }
    public float Speed { get; }
    public float TrailWidth { get; }
    public float OuterGlow { get; }
    public Color CoreColor { get; }
    public Color CrestColor { get; }
    public Color TrailColor { get; }
    public float Opacity { get; }
    public float ShimmerStrength { get; }
    public float FadeStartRatio { get; }
    public bool Controlled { get; }

    public SunriseExpandingWaveEvent(
        uint waveId,
        MapId mapId,
        Vector2 epicenter,
        float startRadius,
        float maxRadius,
        float speed,
        float trailWidth,
        float outerGlow,
        Color coreColor,
        Color crestColor,
        Color trailColor,
        float opacity = 0.88f,
        float shimmerStrength = 1.0f,
        float fadeStartRatio = 0.70f,
        bool controlled = false)
    {
        WaveId = waveId;
        MapId = mapId;
        Epicenter = epicenter;
        StartRadius = startRadius;
        MaxRadius = maxRadius;
        Speed = speed;
        TrailWidth = trailWidth;
        OuterGlow = outerGlow;
        CoreColor = coreColor;
        CrestColor = crestColor;
        TrailColor = trailColor;
        Opacity = opacity;
        ShimmerStrength = shimmerStrength;
        FadeStartRatio = fadeStartRatio;
        Controlled = controlled;
    }
}

/// <summary>
/// Сетевое событие принудительной остановки управляемой расширяющейся волны по её идентификатору.
/// </summary>
[Serializable, NetSerializable]
public sealed class SunriseStopExpandingWaveEvent : EntityEventArgs
{
    public uint WaveId { get; }

    public SunriseStopExpandingWaveEvent(uint waveId)
    {
        WaveId = waveId;
    }
}
