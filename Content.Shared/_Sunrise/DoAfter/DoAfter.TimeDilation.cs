using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.DoAfter;

public sealed partial class DoAfter
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan? ProgressUpdateTime;

    [DataField]
    public TimeSpan ProgressAtUpdate;

    [DataField]
    public float ProgressSpeed = 1f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan? CompletedTime;
}
