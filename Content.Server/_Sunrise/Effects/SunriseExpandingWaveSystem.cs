using System.Numerics;
using Content.Shared._Sunrise.Effects;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Effects;

/// <summary>
/// Серверная система рассылки расширяющихся световых волн (<see cref="SunriseExpandingWaveEvent"/>).
/// Локальные волны отправляются только игрокам в PVS, а станционные — на всю карту.
/// </summary>
public sealed partial class SunriseExpandingWaveSystem : SharedSunriseExpandingWaveSystem
{
    private const float LocalPvsMaxRadius = 20f;
    private uint _nextWaveId = 1;

    public override uint SpawnWave(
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
        if (mapId == MapId.Nullspace || maxRadius <= 0.05f)
            return 0;

        uint waveId = 0;
        if (trackWaveId)
        {
            waveId = _nextWaveId++;
            if (_nextWaveId == 0)
                _nextWaveId = 1;
        }

        var ev = new SunriseExpandingWaveEvent(
            waveId,
            mapId,
            epicenter,
            Math.Max(0f, startRadius),
            maxRadius,
            Math.Max(0.1f, speed),
            Math.Max(0.1f, trailWidth),
            Math.Max(0.05f, outerGlow),
            coreColor,
            crestColor,
            trailColor,
            Math.Clamp(opacity, 0f, 1f),
            Math.Clamp(shimmerStrength, 0f, 1f),
            Math.Clamp(fadeStartRatio, 0f, 0.99f));

        var filter = maxRadius <= LocalPvsMaxRadius
            ? Filter.Pvs(new MapCoordinates(epicenter, mapId))
            : Filter.BroadcastMap(mapId);

        RaiseNetworkEvent(ev, filter);
        return waveId;
    }

    public override void StopWave(uint waveId)
    {
        if (waveId == 0)
            return;

        RaiseNetworkEvent(new SunriseStopExpandingWaveEvent(waveId));
    }
}
