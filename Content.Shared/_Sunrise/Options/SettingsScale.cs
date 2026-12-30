using System.Globalization;
using System.Linq;

namespace Content.Shared._Sunrise.Options;

/// <summary>
/// Делит числовую настройку на конечное число интервалов. Подпись интервала задана в тех же единицах,
/// что и ползунок в меню, поэтому её можно показывать на дашборде без пересчёта.
/// </summary>
public sealed class SettingsScale
{
    // Компенсирует представление десятичных долей во float.
    private const double Tolerance = 0.001;

    private readonly double[] _bounds;
    private readonly string[] _labels;
    private readonly double _factor;

    private SettingsScale(double[] bounds, double factor, string unit, bool exact)
    {
        _bounds = bounds;
        _factor = factor;
        _labels = bounds
            .Select((bound, i) => exact || i == 0 ? Format(bound) + unit : $"{Format(bounds[i - 1])}-{Format(bound)}{unit}")
            .Append($">{Format(bounds[^1])}{unit}")
            .ToArray();
    }

    /// <summary>
    /// Интервалы ползунка в процентах.
    /// </summary>
    /// <param name="fullValue">Значение CVar, которое меню показывает как 100 %.</param>
    /// <param name="max">Правый край ползунка в процентах.</param>
    /// <param name="step">Ширина интервала в процентах.</param>
    public static SettingsScale Percent(double fullValue = 1, int max = 100, int step = 10)
    {
        var bounds = Enumerable.Range(0, max / step + 1).Select(i => (double) i * step).ToArray();
        return new SettingsScale(bounds, 100 / fullValue, "%", false);
    }

    /// <summary>
    /// Отдельная подпись для каждого процента из выпадающего списка.
    /// </summary>
    public static SettingsScale PercentChoices(params double[] percents) => new(percents, 100, "%", true);

    /// <summary>
    /// Отдельная подпись для каждого целого значения.
    /// </summary>
    public static SettingsScale Integers(int min, int max)
    {
        return new SettingsScale(Enumerable.Range(min, max - min + 1).Select(i => (double) i).ToArray(), 1, "", true);
    }

    /// <summary>
    /// Интервалы с заданными верхними границами; граница входит в свой интервал.
    /// </summary>
    public static SettingsScale Ranges(params double[] bounds) => new(bounds, 1, "", false);

    public string GetLabel(double value)
    {
        var scaled = value * _factor;
        var index = Array.FindIndex(_bounds, bound => scaled <= bound + Tolerance);
        return index < 0 ? _labels[^1] : _labels[index];
    }

    public bool IsKnownLabel(string label) => _labels.Contains(label);

    private static string Format(double value) => value.ToString(CultureInfo.InvariantCulture);
}
