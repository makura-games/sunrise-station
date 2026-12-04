using System.Numerics;
using Content.Shared._Sunrise.Effects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Effects;

public sealed partial class ClockworkWaveSystem : EntitySystem
{
    [Dependency] private SharedSunriseExpandingWaveSystem _waves = default!;

    private static readonly EntProtoId HeartbeatShockWave = "SunriseClockworkHeartShockWave";
    private static readonly EntProtoId AwakeningShockWave = "SunriseClockworkAwakeningShockWave";

    public void SpawnHeartbeatShockWave(EntityCoordinates coordinates) => Spawn(HeartbeatShockWave, coordinates);

    public void SpawnAwakeningShockWave(EntityCoordinates coordinates) => Spawn(AwakeningShockWave, coordinates);

    // Волна оглушения Сердца Ратвара (раскалённая медь и багрец)
    public static readonly Color HeartStunCoreColor = Color.FromHex("#FFF2CC");
    public static readonly Color HeartStunCrestColor = Color.FromHex("#FF7A1A");
    public static readonly Color HeartStunTrailColor = Color.FromHex("#B82E0A");

    // Волна исцеления Сердца Ратвара (золотисто-изумрудный)
    public static readonly Color HeartHealCoreColor = Color.FromHex("#F2FFE8");
    public static readonly Color HeartHealCrestColor = Color.FromHex("#74E88B");
    public static readonly Color HeartHealTrailColor = Color.FromHex("#28965A");

    private readonly record struct WaveVisualProfile(float StartRadius, float Speed, float TrailWidth, float OuterGlow, float Opacity, float Shimmer, float FadeStart);
    private static readonly WaveVisualProfile StunProfile = new(0.5f, 14f, 2.2f, 1f, 0.85f, 1f, 0.70f);
    private static readonly WaveVisualProfile HealProfile = new(0.5f, 11f, 2f, 1f, 0.80f, 0.85f, 0.70f);

    /// <summary>
    /// Запускает волну оглушения Сердца Ратвара.
    /// </summary>
    public uint SpawnHeartStunWave(MapCoordinates mapCoords, float maxRadius)
    {
        if (mapCoords.MapId == MapId.Nullspace || maxRadius <= Content.Shared._Sunrise.Effects.SunriseWaveLimits.MinimumRadius)
            return 0;

        return _waves.SpawnWave(
            mapCoords.MapId,
            mapCoords.Position,
            startRadius: StunProfile.StartRadius,
            maxRadius: maxRadius,
            speed: StunProfile.Speed,
            trailWidth: StunProfile.TrailWidth,
            outerGlow: StunProfile.OuterGlow,
            coreColor: HeartStunCoreColor,
            crestColor: HeartStunCrestColor,
            trailColor: HeartStunTrailColor,
            opacity: StunProfile.Opacity,
            shimmerStrength: StunProfile.Shimmer,
            fadeStartRatio: StunProfile.FadeStart);
    }

    /// <summary>
    /// Запускает волну исцеления Сердца Ратвара.
    /// </summary>
    public uint SpawnHeartHealWave(MapCoordinates mapCoords, float maxRadius)
    {
        if (mapCoords.MapId == MapId.Nullspace || maxRadius <= Content.Shared._Sunrise.Effects.SunriseWaveLimits.MinimumRadius)
            return 0;

        return _waves.SpawnWave(
            mapCoords.MapId,
            mapCoords.Position,
            startRadius: HealProfile.StartRadius,
            maxRadius: maxRadius,
            speed: HealProfile.Speed,
            trailWidth: HealProfile.TrailWidth,
            outerGlow: HealProfile.OuterGlow,
            coreColor: HeartHealCoreColor,
            crestColor: HeartHealCrestColor,
            trailColor: HeartHealTrailColor,
            opacity: HealProfile.Opacity,
            shimmerStrength: HealProfile.Shimmer,
            fadeStartRatio: HealProfile.FadeStart);
    }

}
