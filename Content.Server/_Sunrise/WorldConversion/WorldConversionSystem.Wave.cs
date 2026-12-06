using System.Numerics;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.EntityEffects;
using Content.Shared.Station.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Server._Sunrise.WorldConversion;

public sealed partial class WorldConversionSystem
{
    [Dependency] private SharedEntityEffectsSystem _entityEffects = default!;
    [Dependency] private ISerializationManager _waveSerialization = default!;

    [Dependency] private Robust.Shared.Audio.Systems.SharedAudioSystem _waveAudio = default!;

    private WorldConversionWaveSettings? _waveSettings;
    private EntityUid? _waveUser;
    private bool _waveGlobalStartSound;
    private float _waveMaxRadius;

    private float WaveFrontRadius => Math.Min((_waveCurrentRing + 1) * WaveRingStep, _waveMaxRadius);

    /// <summary>Запускает прототип волны с необязательным переопределением длительности и радиуса.</summary>
    public bool TryStartWaveFromPrototype(MapCoordinates epicenter, ProtoId<WorldConversionWavePrototype> wave,
        EntityUid? user = null, float? duration = null, float? radius = null, bool? replaceActive = null, bool globalStartSound = false)
    {
        if (!_proto.TryIndex(wave, out var prototype))
            return false;

        var settings = _waveSerialization.CreateCopy(prototype.Settings, notNullableOverride: true);
        if (replaceActive is { } replace)
            settings.ReplaceActive = replace;
        if (duration is { } seconds)
            settings.Duration = seconds;
        if (radius is { } limit)
            settings.Radius = limit;
        if (!TryStartWave(epicenter, prototype.ConversionMap, settings, user))
            return false;

        _waveGlobalStartSound = globalStartSound;
        return true;
    }

    private void ApplyWaveEnvironment(EntityUid entity, WorldConversionEntityResult result,
        WorldConversionEntityReachedEvent reached)
    {
        if (_waveSettings is not { } settings || reached.ConversionMap != _waveMapProtoId ||
            result == WorldConversionEntityResult.Protected ||
            TerminatingOrDeleted(entity))
            return;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        _entityEffects.TryApplyEffects(entity, settings.EnvironmentEffects, user: _waveUser);
        reached.LightProcessingTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
        if (result != WorldConversionEntityResult.NoAnalogue)
            return;
        started = System.Diagnostics.Stopwatch.GetTimestamp();
        _entityEffects.TryApplyEffects(entity, settings.NoAnalogueEffects, user: _waveUser);
        reached.TintProcessingTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
    }

    private void OnWaveRequested(WorldConversionWaveRequestedEvent args)
    {
        args.Started = TryStartWave(_transform.ToMapCoordinates(args.Center), args.MapId, args.Settings, args.User);
    }

    /// <summary>
    /// Запускает бюджетную конверсию от эпицентра по выбранной карте замен.
    /// Отсутствие радиуса охватывает все выбранные гриды. Замена активной волны требует настройки ReplaceActive.
    /// </summary>
    public bool TryStartWave(MapCoordinates epicenter, ProtoId<WorldConversionMapPrototype> conversionMap,
        WorldConversionWaveSettings? settings = null, EntityUid? user = null)
    {
        settings ??= new WorldConversionWaveSettings();
        if (!_proto.TryIndex(conversionMap, out var mapProto) || !_maps.MapExists(epicenter.MapId) ||
            !float.IsFinite(epicenter.X) || !float.IsFinite(epicenter.Y) ||
            !float.IsFinite(settings.Duration) || settings.Duration <= 0 ||
            settings.Radius is { } radius && (!float.IsFinite(radius) || radius <= 0))
            return false;

        if (HasPendingConversions && !settings.ReplaceActive)
            return false;

        ClearPendingConversions();
        EnsureCacheForMap(mapProto);
        _targetGridsBuffer.Clear();
        if (settings.StationOnly)
        {
            var stationQuery = AllEntityQuery<StationDataComponent>();
            while (stationQuery.MoveNext(out _, out var stationData))
            {
                foreach (var gridUid in stationData.Grids)
                {
                    if (_xformQuery.TryComp(gridUid, out var xform) && xform.MapID == epicenter.MapId)
                        _targetGridsBuffer.Add(gridUid);
                }
            }
        }

        if (_targetGridsBuffer.Count == 0)
        {
            var gridQuery = AllEntityQuery<MapGridComponent, TransformComponent>();
            while (gridQuery.MoveNext(out var gridUid, out _, out var xform))
            {
                if (xform.MapID == epicenter.MapId)
                    _targetGridsBuffer.Add(gridUid);
            }
        }

        if (_targetGridsBuffer.Count == 0)
            return false;

        _prepGrids.Clear();
        foreach (var gridUid in _targetGridsBuffer)
            _prepGrids.Add(gridUid);

        var extent = 1f;
        foreach (var gridUid in _prepGrids)
        {
            if (!_gridQuery.TryComp(gridUid, out var grid))
                continue;
            var bounds = _transform.GetWorldMatrix(gridUid).TransformBox(grid.LocalAABB);
            foreach (var corner in new[] { bounds.BottomLeft, bounds.BottomRight, bounds.TopLeft, bounds.TopRight })
                extent = Math.Max(extent, Vector2.Distance(corner, epicenter.Position));
        }

        ResetWaveMetrics();
        _waveSettings = _waveSerialization.CreateCopy(settings, notNullableOverride: true);
        _waveUser = user;
        _waveGlobalStartSound = false;
        _waveMaxRadius = settings.Radius ?? ((int)(extent / WaveRingStep) + 1) * WaveRingStep;
        _waveRingCount = Math.Max(1, (int)MathF.Ceiling(_waveMaxRadius / WaveRingStep));
        _waveTileMillisecondsPerTile = 0.025;
        _waveClearDecals = mapProto.ClearDecalsOnFloorConvert;
        _waveCompletedRadius = 0;
        _waveMapId = epicenter.MapId;
        _waveEpicenter = epicenter.Position;
        _waveMapProtoId = conversionMap;
        _activeBulkMapId = conversionMap;
        _waveFastMode = settings.Duration < FastWaveDurationThresholdSeconds;
        _waveApplyEntityEffects = settings.ApplyEntityEffects;
        _waveActive = true;
        _waveStepInterval = Math.Max(FastWaveStepIntervalSeconds, settings.Duration / _waveRingCount);
        _waveStepTimer = _waveStepInterval;
        BeginRingPreparation(mapProto);
        return true;
    }
}
