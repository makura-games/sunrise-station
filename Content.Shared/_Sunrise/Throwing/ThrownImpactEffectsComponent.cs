using Content.Shared.EntityEffects;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.Throwing;

/// <summary>Однократно применяет эффекты к отброшенной цели при ударе о твёрдое неподвижное препятствие.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class ThrownImpactEffectsComponent : Component
{
    [DataField]
    public EntityUid? Origin;

    [DataField]
    public EntityEffect[] Effects = [];

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ExpireTime;
}
