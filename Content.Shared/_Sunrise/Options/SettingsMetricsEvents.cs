using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Options;

[Serializable, NetSerializable]
public sealed class SettingsMetricsRequestEvent(int requestId) : EntityEventArgs
{
    public readonly int RequestId = requestId;
}

[Serializable, NetSerializable]
public sealed class SettingsMetricsResponseEvent(int requestId, int version, ushort[] values) : EntityEventArgs
{
    public readonly int RequestId = requestId;
    public readonly int Version = version;
    public readonly ushort[] Values = values;
}
