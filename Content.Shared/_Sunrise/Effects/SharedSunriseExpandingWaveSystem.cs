using System.Numerics;
using Robust.Shared.Map;

namespace Content.Shared._Sunrise.Effects;

/// <summary>
/// Общая базовая система запуска универсальных расширяющихся волн (<c>SunriseExpandingWave</c>).
/// На сервере рассылает события клиентам; на клиенте вызовы безопасны и не выполняют сетевых действий.
/// </summary>
public abstract partial class SharedSunriseExpandingWaveSystem : EntitySystem
{
    // ЭМИ-волна (электрический циан и глубокий синий)
    public static readonly Color EmpCoreColor = Color.FromHex("#EBF9FF");
    public static readonly Color EmpCrestColor = Color.FromHex("#38C6FF");
    public static readonly Color EmpTrailColor = Color.FromHex("#1A4FD9");

    /// <summary>
    /// Запускает расширяющуюся световую волну в мировых координатах.
    /// Возвращает идентификатор управляемой волны (если <paramref name="trackWaveId"/> == true) или 0.
    /// </summary>
    public virtual uint SpawnWave(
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
        bool trackWaveId = false,
        bool controlled = false)
    {
        return 0;
    }

    /// <summary>Запускает кольцо с заданным оформлением и независимо заданной геометрией фронта.</summary>
    public uint SpawnWave(MapId mapId, Vector2 epicenter, float startRadius, float maxRadius, float speed,
        SunriseWaveVisualProfile visual, bool trackWaveId = false, bool controlled = false)
    {
        return SpawnWave(mapId, epicenter, startRadius, maxRadius, speed,
            visual.TrailWidth, visual.OuterGlow, visual.CoreColor, visual.CrestColor, visual.TrailColor,
            visual.Opacity, visual.ShimmerStrength, visual.FadeStartRatio, trackWaveId, controlled);
    }

    /// <summary>
    /// Подтверждает фактически завершённый радиус управляемой волны.
    /// </summary>
    public virtual void UpdateProgress(uint waveId, MapId mapId, float completedRadius, float nextRadius)
    {
    }

    /// <summary>Останавливает ранее запущенную управляемую волну по её идентификатору.</summary>
    public virtual void StopWave(uint waveId)
    {
    }

    /// <summary>
    /// Запускает ЭМИ-волну с автоматическим подбором ширины и скорости под указанный радиус.
    /// </summary>
    public uint SpawnEmpWave(MapCoordinates coordinates, float radius, SunriseEmpVisualProfile profile)
        => SpawnEmpWave(coordinates, radius, profile.TrailWidth, profile.Speed, profile.Opacity);

    public uint SpawnEmpWave(
        MapCoordinates mapCoords,
        float maxRadius,
        float? trailWidth = null,
        float? speed = null,
        float opacity = 0.88f)
    {
        if (mapCoords.MapId == MapId.Nullspace || maxRadius <= Content.Shared._Sunrise.Effects.SunriseWaveLimits.MinimumRadius)
            return 0;

        var resolvedTrail = trailWidth ?? (maxRadius >= 15f ? 4.0f : Math.Clamp(maxRadius * 0.35f, 0.9f, 2.2f));
        var resolvedSpeed = speed ?? Math.Clamp(14f + maxRadius * 0.4f, 14f, 28f);
        var outerGlow = Math.Clamp(maxRadius * 0.18f, 0.45f, 1.25f);
        var startRadius = MathF.Min(0.4f, maxRadius * 0.15f);

        return SpawnWave(
            mapCoords.MapId,
            mapCoords.Position,
            startRadius,
            maxRadius,
            resolvedSpeed,
            resolvedTrail,
            outerGlow,
            EmpCoreColor,
            EmpCrestColor,
            EmpTrailColor,
            opacity: opacity,
            shimmerStrength: 0.9f,
            fadeStartRatio: 0.70f);
    }

}
