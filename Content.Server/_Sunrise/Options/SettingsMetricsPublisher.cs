using System.Linq;
using Content.Shared._Sunrise.Options;
using Prometheus;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Options;

/// <summary>
/// Публикует распределение настроек в Prometheus. Идентификаторы игроков в метки не попадают.
/// </summary>
public sealed class SettingsMetricsPublisher(IPrototypeManager prototypes)
{
    // Точные комбинации остаются в БД, а число рядов Prometheus ограничено для каждого действия.
    private const int MaxBindingLabels = 8;

    private static readonly Gauge Players = Metrics.CreateGauge(
        "sunrise_player_settings",
        "Players by population and normalized client setting value.",
        new GaugeConfiguration { LabelNames = ["population", "setting", "value"] });

    private static readonly Gauge Respondents = Metrics.CreateGauge(
        "sunrise_player_settings_respondents",
        "Players with a settings snapshot by population.",
        new GaugeConfiguration { LabelNames = ["population"] });

    private readonly Dictionary<string, HashSet<(string Setting, string Label)>> _published = new();

    /// <summary>
    /// Заменяет опубликованный срез.
    /// </summary>
    /// <param name="players">Размер аудитории. Игроки без записи о настройке учитываются со значением по умолчанию.</param>
    /// <param name="changed">Число игроков с каждым значением, отличающимся от значения по умолчанию.</param>
    public void Publish(string population, int players, IEnumerable<(string Setting, string Label, int Count)> changed)
    {
        var changedBySetting = changed.ToLookup(row => row.Setting);
        var published = new HashSet<(string, string)>();

        foreach (var setting in SettingsMetricsCatalog.Settings)
        {
            foreach (var (label, count) in CountLabels(setting, players, changedBySetting[setting.Name]))
            {
                Players.WithLabels(population, setting.Name, label).Set(count);
                published.Add((setting.Name, label));
            }
        }

        RemoveSeries(population, published);
        _published[population] = published;
        Respondents.WithLabels(population).Set(players);
    }

    public void Clear()
    {
        foreach (var population in _published.Keys)
        {
            RemoveSeries(population, []);
            Respondents.RemoveLabelled(population);
        }

        _published.Clear();
    }

    private Dictionary<string, int> CountLabels(
        SettingsMetricDefinition setting,
        int players,
        IEnumerable<(string Setting, string Label, int Count)> changed)
    {
        var isBinding = setting.KeyFunction != null;
        var result = new Dictionary<string, int>();
        var changedPlayers = 0;

        foreach (var (_, label, count) in changed.OrderByDescending(row => row.Count).ThenBy(row => row.Label, StringComparer.Ordinal))
        {
            // Подпись из БД могла устареть, например после удаления прототипа.
            var isPublished = setting.IsKnownLabel(label, prototypes) && (!isBinding || result.Count < MaxBindingLabels);
            var fallback = isBinding ? SettingsKeyBindingEncoding.OtherLabel : SettingsMetricDefinition.CustomLabel;
            var key = isPublished ? label : fallback;

            result[key] = result.GetValueOrDefault(key) + count;
            changedPlayers += count;
        }

        // Размер аудитории и счётчики читаются разными запросами, поэтому разность может уйти ниже нуля.
        var unchanged = Math.Max(0, players - changedPlayers);
        if (unchanged > 0)
            result[setting.DefaultLabel] = result.GetValueOrDefault(setting.DefaultLabel) + unchanged;

        return result;
    }

    private void RemoveSeries(string population, HashSet<(string Setting, string Label)> keep)
    {
        if (!_published.TryGetValue(population, out var previous))
            return;

        foreach (var (setting, label) in previous)
        {
            if (!keep.Contains((setting, label)))
                Players.RemoveLabelled(population, setting, label);
        }
    }
}
