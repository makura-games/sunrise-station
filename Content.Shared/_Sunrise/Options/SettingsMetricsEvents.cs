using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Options;

/// <summary>
/// Настройки клиента, отличающиеся от значений по умолчанию: имя настройки и подпись значения.
/// </summary>
[Serializable, NetSerializable]
public sealed class SettingsMetricsReportEvent(Dictionary<string, string> values) : EntityEventArgs
{
    public readonly Dictionary<string, string> Values = values;
}
