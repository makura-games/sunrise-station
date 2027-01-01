using System.Linq;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Shared.AlertLevel;

namespace Content.Server._Sunrise.StationMetrics;

public sealed partial class StationMetricsSystem
{
    /*
     * История кодов тревоги и диагностический стресс от них.
     */

    private const string FallbackAlertLevel = "green";
    private const float NonDefaultAlertStress = 10f;
    private const float CriticalAlertStress = 10f;
    private const int CriticalAlertLevel = 5;

    private static readonly TimeSpan AlertHistoryWindow = TimeSpan.FromHours(1);

    private readonly Dictionary<EntityUid, List<AlertLevelHistoryEntry>> _alertLevelHistory = new();

    private void OnAlertLevelChanged(ref SunriseAlertLevelChangedEvent ev)
    {
        if (HasComp<MainStationComponent>(ev.Station))
            RecordAlertLevel(ev.Station, ev.AlertLevel.Id);
    }

    /// <summary>
    /// Запоминает коды, действующие на старте раунда, как точку отсчёта истории.
    /// </summary>
    private void RecordInitialAlertLevels()
    {
        var query = EntityQueryEnumerator<AlertLevelComponent, MainStationComponent>();
        while (query.MoveNext(out var station, out var alert, out _))
        {
            if (_alertLevel.TryGetLevel((station, alert), out var current) && current is { } level)
                RecordAlertLevel(station, level.Id);
        }
    }

    private void RecordAlertLevel(EntityUid station, string level)
    {
        if (!_alertLevelHistory.TryGetValue(station, out var history))
        {
            history = new List<AlertLevelHistoryEntry>();
            _alertLevelHistory[station] = history;
        }

        if (history.Count > 0 && history[^1].Level.Equals(level, StringComparison.OrdinalIgnoreCase))
            return;

        history.Add(new AlertLevelHistoryEntry(_timing.CurTime, level));

        // Последняя запись до начала окна нужна, чтобы знать код на его границе.
        var cutoff = _timing.CurTime - AlertHistoryWindow;
        var keepIndex = history.FindLastIndex(entry => entry.Time <= cutoff);
        if (keepIndex > 0)
            history.RemoveRange(0, keepIndex);
    }

    /// <summary>
    /// Стресс от доли времени вне обычного кода за последний час и надбавка за критические коды.
    /// </summary>
    private float CalculateAlertLevelStress()
    {
        var now = _timing.CurTime;
        var windowStart = now - AlertHistoryWindow;
        if (windowStart < _roundStartTime)
            windowStart = _roundStartTime;

        if (now <= windowStart)
            return 0f;

        var stresses = new List<float>();
        var query = EntityQueryEnumerator<AlertLevelComponent, MainStationComponent>();
        while (query.MoveNext(out var station, out var alert, out _))
        {
            var defaultLevel = FallbackAlertLevel;
            if (_alertLevel.TryGetDefaultLevel((station, alert), out var resolvedDefault) && resolvedDefault is { } known)
                defaultLevel = known.Id;

            string? currentLevel = null;
            if (_alertLevel.TryGetLevel((station, alert), out var resolvedCurrent) && resolvedCurrent is { } active)
                currentLevel = active.Id;

            var stress = NonDefaultAlertStress * (1f - GetDefaultLevelShare(station, defaultLevel, currentLevel, windowStart, now));
            if (currentLevel != null && GetAlertLevelNumeric(currentLevel) >= CriticalAlertLevel)
                stress += CriticalAlertStress;

            stresses.Add(stress);
        }

        return stresses.Count > 0 ? stresses.Average() : 0f;
    }

    private float GetDefaultLevelShare(
        EntityUid station,
        string defaultLevel,
        string? currentLevel,
        TimeSpan windowStart,
        TimeSpan now)
    {
        // Без истории код не менялся с начала наблюдения.
        if (!_alertLevelHistory.TryGetValue(station, out var history) || history.Count == 0)
            return IsDefault(currentLevel ?? defaultLevel) ? 1f : 0f;

        var level = history[0].Level;
        var intervalStart = windowStart;
        var defaultDuration = TimeSpan.Zero;

        foreach (var entry in history)
        {
            if (entry.Time > windowStart)
            {
                if (IsDefault(level))
                    defaultDuration += entry.Time - intervalStart;

                intervalStart = entry.Time;
            }

            level = entry.Level;
        }

        if (IsDefault(level))
            defaultDuration += now - intervalStart;

        return (float) (defaultDuration / (now - windowStart));

        bool IsDefault(string value) => value.Equals(defaultLevel, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Возвращает числовой код тревоги основной станции или -1, если он неизвестен.
    /// </summary>
    private double GetMainAlertLevelNumeric()
    {
        return TryGetMainAlertLevel(out var level) ? GetAlertLevelNumeric(level) : -1;
    }

    /// <summary>
    /// Возвращает текущий код тревоги первой основной станции.
    /// </summary>
    public bool TryGetMainAlertLevel(out string level)
    {
        level = FallbackAlertLevel;
        var query = EntityQueryEnumerator<AlertLevelComponent, MainStationComponent>();
        if (!query.MoveNext(out var station, out var alert, out _))
            return false;

        if (!_alertLevel.TryGetLevel((station, alert), out var current) || current is not { } known)
            return false;

        level = known.Id;
        return true;
    }

    /// <summary>
    /// Переводит код тревоги в число для графиков, неизвестный код даёт -1.
    /// </summary>
    public static double GetAlertLevelNumeric(string level)
    {
        return level.ToLowerInvariant() switch
        {
            "green" => 0,
            "blue" => 1,
            "violet" => 2,
            "yellow" => 3,
            "red" => 4,
            "gamma" => 5,
            "delta" or "deltanuke" => 6,
            "epsilon" => 7,
            _ => -1,
        };
    }

    private readonly record struct AlertLevelHistoryEntry(TimeSpan Time, string Level);
}
