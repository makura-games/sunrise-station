using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Projectiles;

/// <summary>Таймер существует только пока предмет находится в теле.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class EmbeddedDamageTimerComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextCheck;
}
