using System.Diagnostics;

namespace Content.Server._Sunrise.WorldConversion;

public sealed partial class WorldConversionSystem
{
    /// <summary>Число записанных тайлов текущей или последней волны.</summary>
    public int WaveConvertedTiles => _waveTileCount;

    /// <summary>Суммарное время записи тайлов, включая синхронные обработчики событий.</summary>
    public double WaveTileMilliseconds => _waveTileTicks * 1000.0 / Stopwatch.Frequency;

    /// <summary>Время пакетного удаления декалей внутри обработки тайлов.</summary>
    public double WaveDecalMilliseconds => _waveDecalTicks * 1000.0 / Stopwatch.Frequency;

    /// <summary>Наибольшее измеренное время Update текущей или последней волны.</summary>
    public double WaveMaxUpdateMilliseconds => _waveMaxUpdateMilliseconds;

    /// <summary>Наибольшее время записи одного пакета тайлов текущей или последней волны.</summary>
    public double WaveMaxTileBatchMilliseconds => _waveMaxTileBatchMilliseconds;

    private long _wavePreparationTicks;
    private long _waveLookupTicks;
    private long _waveReplacementTicks;
    private long _waveEffectsTicks;
    private long _waveTileTicks;
    private long _waveLightTicks;
    private long _waveTintTicks;
    private int _waveLookupCount;
    private int _waveReplacementCount;
    private long _waveDecalTicks;
    private int _waveRemovedDecals;
    private int _waveTileBatchCount;
    private int _waveTileCount;
    private double _waveMaxTileBatchMilliseconds;
    private double _waveMaxUpdateMilliseconds;

    private void ResetWaveMetrics()
    {
        _wavePreparationTicks = _waveLookupTicks = _waveReplacementTicks = _waveEffectsTicks =
            _waveTileTicks = _waveLightTicks = _waveTintTicks = 0;
        _waveLookupCount = _waveReplacementCount = 0;
        _waveDecalTicks = 0;
        _waveRemovedDecals = _waveTileBatchCount = _waveTileCount = 0;
        _waveMaxTileBatchMilliseconds = _waveMaxUpdateMilliseconds = 0;
    }

    /// <summary>Итоговые замеры волны: поиск входит в подготовку, удаление декалей — в тайлы, свет и tint — в эффекты.</summary>
    private void LogWaveMetrics()
    {
        static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
        Log.Info($"World conversion profile: radius={Math.Min(_waveMaxRadius, _waveCurrentRing * WaveRingStep):F1}, " +
                 $"preparation={Ms(_wavePreparationTicks):F1}ms (lookup={Ms(_waveLookupTicks):F1}ms, calls={_waveLookupCount}), " +
                 $"replacements={Ms(_waveReplacementTicks):F1}ms (count={_waveReplacementCount}), " +
                 $"tiles={Ms(_waveTileTicks):F1}ms (count={_waveTileCount}, batches={_waveTileBatchCount}, " +
                 $"maxBatch={_waveMaxTileBatchMilliseconds:F1}ms, decals={Ms(_waveDecalTicks):F1}ms, removed={_waveRemovedDecals}), " +
                 $"maxUpdate={_waveMaxUpdateMilliseconds:F1}ms, effects={Ms(_waveEffectsTicks):F1}ms " +
                 $"(tint={Ms(_waveTintTicks):F1}ms, light={Ms(_waveLightTicks):F1}ms)");
    }

    /// <summary>Публикует непрерывный радиус в пределах обработанной части активного кольца.</summary>
    private void PublishWaveProgress()
    {
        if (!_waveActive || !_waveStarted)
            return;
        var preparedSectors = Math.Max(0, _waveSectorCursor - (_sectorBox.HasValue ? 1 : 0));
        var progress = _wavePreparing
            ? Math.Clamp((float)preparedSectors / Math.Max(1, _waveRingSectors.Count), 0f, 0.99f)
            : 1f;
        if (_pendingWaveTilesQueue.Count > 0 || _pendingEntitiesQueue.Count > 0)
            progress = Math.Min(progress, 0.99f);
        var convertedRadius = Math.Min(_waveMaxRadius, (_waveCurrentRing + progress) * WaveRingStep);
        var speed = WaveRingStep / _waveStepInterval;
        // Передаём фактический фронт: дополнительное сглаживание здесь задерживает клиентское кольцо.
        _waveCompletedRadius = Math.Max(_waveCompletedRadius, convertedRadius);
        // Запас прогноза покрывает интервал сетевых пакетов даже при скорости больше десяти тайлов в секунду.
        var nextRadius = Math.Min(_waveMaxRadius,
            Math.Max((_waveCurrentRing + 1) * WaveRingStep, _waveCompletedRadius + speed * 0.25f));
        _expandingWave.UpdateProgress(_activeWaveId, _waveMapId, _waveCompletedRadius, nextRadius);
    }
}
