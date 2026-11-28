using System.Numerics;
using Content.Shared._Sunrise.Effects;
using Robust.Shared.Map;

namespace Content.Shared._Sunrise.ClockworkCult.Effects;

public sealed partial class ClockworkWaveSystem : EntitySystem
{
    [Dependency] private SharedSunriseExpandingWaveSystem _waves = default!;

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

    /// <summary>
    /// Запускает волну оглушения Сердца Ратвара.
    /// </summary>
    public uint SpawnHeartStunWave(MapCoordinates mapCoords, float maxRadius)
    {
        if (mapCoords.MapId == MapId.Nullspace || maxRadius <= 0.05f)
            return 0;

        return _waves.SpawnWave(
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

        return _waves.SpawnWave(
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

        return _waves.SpawnWave(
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
