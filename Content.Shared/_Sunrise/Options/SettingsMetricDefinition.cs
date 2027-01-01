using System.Linq;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Options;

/// <summary>
/// Описывает одну собираемую настройку и сводит её значение к конечному набору подписей.
/// Произвольный текст никогда не передаётся: он заменяется на <see cref="CustomLabel"/>.
/// </summary>
public sealed class SettingsMetricDefinition
{
    public const string DefaultValueLabel = "default";
    public const string CustomLabel = "custom";

    public readonly string Name;
    public readonly CVarDef? CVar;
    public readonly BoundKeyFunction? KeyFunction;

    /// <summary>
    /// Подпись значения по умолчанию. Клиент её не отправляет, а сервер вычисляет число таких игроков сам.
    /// </summary>
    public readonly string DefaultLabel;

    private readonly Func<object, IPrototypeManager, string> _getLabel;
    private readonly Func<string, IPrototypeManager, bool> _isKnownLabel;

    private SettingsMetricDefinition(
        CVarDef cvar,
        string defaultLabel,
        Func<object, IPrototypeManager, string> getLabel,
        Func<string, IPrototypeManager, bool> isKnownLabel)
    {
        Name = cvar.Name;
        CVar = cvar;
        DefaultLabel = defaultLabel;
        _getLabel = getLabel;
        _isKnownLabel = isKnownLabel;
    }

    private SettingsMetricDefinition(BoundKeyFunction function)
    {
        Name = "input.binding." + function.FunctionName;
        KeyFunction = function;
        DefaultLabel = DefaultValueLabel;
        _getLabel = (_, _) => CustomLabel;
        _isKnownLabel = (label, _) => SettingsKeyBindingEncoding.IsKnownLabel(label);
    }

    public static SettingsMetricDefinition Toggle(CVarDef<bool> cvar)
    {
        return new SettingsMetricDefinition(cvar,
            ToggleLabel(cvar.DefaultValue),
            (value, _) => ToggleLabel(value),
            (label, _) => label is "true" or "false");
    }

    public static SettingsMetricDefinition Number(CVarDef<int> cvar, SettingsScale scale) =>
        Number(cvar, scale, value => (int) value);

    public static SettingsMetricDefinition Number(CVarDef<float> cvar, SettingsScale scale) =>
        Number(cvar, scale, value => (float) value);

    /// <summary>
    /// Строковая настройка с известными вариантами. Остальные значения учитываются как <see cref="CustomLabel"/>.
    /// </summary>
    public static SettingsMetricDefinition Choice(CVarDef<string> cvar, params string[] choices)
    {
        return Text(cvar, (value, _) => choices.Contains(value));
    }

    /// <summary>
    /// Строковая настройка с ID прототипа, поэтому новые прототипы учитываются без правки каталога.
    /// </summary>
    public static SettingsMetricDefinition Prototype<T>(CVarDef<string> cvar) where T : class, IPrototype
    {
        return Text(cvar, (value, prototypes) => prototypes.HasIndex<T>(value));
    }

    public static SettingsMetricDefinition Binding(BoundKeyFunction function) => new(function);

    /// <summary>
    /// Возвращает подпись текущего значения CVar.
    /// </summary>
    public string GetLabel(object value, IPrototypeManager prototypes) => _getLabel(value, prototypes);

    /// <summary>
    /// Проверяет подпись, полученную от клиента или из БД.
    /// </summary>
    public bool IsKnownLabel(string label, IPrototypeManager prototypes)
    {
        return label == DefaultLabel || _isKnownLabel(label, prototypes);
    }

    private static SettingsMetricDefinition Number(CVarDef cvar, SettingsScale scale, Func<object, double> toDouble)
    {
        return new SettingsMetricDefinition(cvar,
            scale.GetLabel(toDouble(cvar.DefaultValue)),
            (value, _) => scale.GetLabel(toDouble(value)),
            (label, _) => scale.IsKnownLabel(label));
    }

    private static SettingsMetricDefinition Text(CVarDef<string> cvar, Func<string, IPrototypeManager, bool> isKnown)
    {
        // Пустая строка в меню означает выбор по умолчанию.
        var defaultLabel = cvar.DefaultValue.Length == 0 ? DefaultValueLabel : cvar.DefaultValue;
        return new SettingsMetricDefinition(cvar,
            defaultLabel,
            (value, prototypes) =>
            {
                var text = (string) value;
                if (text == cvar.DefaultValue)
                    return defaultLabel;

                return isKnown(text, prototypes) ? text : CustomLabel;
            },
            (label, prototypes) => label == CustomLabel || isKnown(label, prototypes));
    }

    private static string ToggleLabel(object value) => value is true ? "true" : "false";
}
