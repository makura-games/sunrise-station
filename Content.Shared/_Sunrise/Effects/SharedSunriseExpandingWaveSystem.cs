using System.Numerics;
using Robust.Shared.Map;

namespace Content.Shared._Sunrise.Effects;

/// <summary>
/// Общая базовая система запуска универсальных расширяющихся волн (<c>SunriseExpandingWave</c>).
/// На сервере рассылает события клиентам; на клиенте вызовы безопасны и не выполняют сетевых действий.
/// </summary>
public abstract partial class SharedSunriseExpandingWaveSystem : EntitySystem
{
    // Финальная волна конвертации (золото и янтарная бронза)
    public static readonly Color ConversionCoreColor = Color.FromHex("#FFF7D1");
    public static readonly Color ConversionCrestColor = Color.FromHex("#FFC73D");
    public static readonly Color ConversionTrailColor = Color.FromHex("#DB851A");

    // Волна оглушения Сердца Ратвара (раскалённая медь и багрец)
    public static readonly Color HeartStunCoreColor = Color.FromHex("#FFF2CC");
    public static readonly Color HeartStunCrestColor = Color.FromHex("#FF7A1A");
    public static readonly Color HeartStunTrailColor = Color.FromHex("#B82E0A");

    // Волна исцеления Сердца Ратвара (золотисто-изумрудный)
    public static readonly Color HeartHealCoreColor = Color.FromHex("#F2FFE8");
    public static readonly Color HeartHealCrestColor = Color.FromHex("#74E88B");
    public static readonly Color HeartHealTrailColor = Color.FromHex("#28965A");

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
        bool trackWaveId = false)
    {
        return 0;
    }

    /// <summary>
    /// Останавливает ранее запущенную управляемую волну по её идентификатору.
    /// </summary>
    public virtual void StopWave(uint waveId)
    {
    }

    /// <summary>
    /// Запускает ЭМИ-волну с автоматическим подбором ширины и скорости под указанный радиус.
    /// </summary>
    public uint SpawnEmpWave(
        MapCoordinates mapCoords,
        float maxRadius,
        float? trailWidth = null,
        float? speed = null,
        float opacity = 0.88f)
    {
        if (mapCoords.MapId == MapId.Nullspace || maxRadius <= 0.05f)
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

    /// <summary>
    /// Запускает волну оглушения Сердца Ратвара.
    /// </summary>
    public uint SpawnHeartStunWave(MapCoordinates mapCoords, float maxRadius)
    {
        if (mapCoords.MapId == MapId.Nullspace || maxRadius <= 0.05f)
            return 0;

        return SpawnWave(
            mapCoords.MapId,
            mapCoords.Position,
            startRadius: 0.5f,
            maxRadius: maxRadius,
            speed: 14f,
            trailWidth: 2.2f,
            outerGlow: 1.0f,
            coreColor: HeartStunCoreColor,
            crestColor: HeartStunCrestColor,
            trailColor: HeartStunTrailColor,
            opacity: 0.85f,
            shimmerStrength: 1.0f,
            fadeStartRatio: 0.70f);
    }

    /// <summary>
    /// Запускает волну исцеления Сердца Ратвара.
    /// </summary>
    public uint SpawnHeartHealWave(MapCoordinates mapCoords, float maxRadius)
    {
        if (mapCoords.MapId == MapId.Nullspace || maxRadius <= 0.05f)
            return 0;

        return SpawnWave(
            mapCoords.MapId,
            mapCoords.Position,
            startRadius: 0.5f,
            maxRadius: maxRadius,
            speed: 11f,
            trailWidth: 2.0f,
            outerGlow: 1.0f,
            coreColor: HeartHealCoreColor,
            crestColor: HeartHealCrestColor,
            trailColor: HeartHealTrailColor,
            opacity: 0.80f,
            shimmerStrength: 0.85f,
            fadeStartRatio: 0.70f);
    }

    /// <summary>
    /// Запускает управляемую финальную волну конвертации станции.
    /// </summary>
    public uint SpawnConversionWave(
        MapId mapId,
        Vector2 epicenter,
        float startRadius,
        float maxRadius,
        float speed)
    {
        if (mapId == MapId.Nullspace || maxRadius <= 0.05f)
            return 0;

        return SpawnWave(
            mapId,
            epicenter,
            startRadius: startRadius,
            maxRadius: maxRadius,
            speed: speed,
            trailWidth: 6.0f,
            outerGlow: 1.5f,
            coreColor: ConversionCoreColor,
            crestColor: ConversionCrestColor,
            trailColor: ConversionTrailColor,
            opacity: 0.92f,
            shimmerStrength: 1.0f,
            fadeStartRatio: 0.80f,
            trackWaveId: true);
    }
}
