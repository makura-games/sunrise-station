using Content.Shared.EntityEffects;

namespace Content.Shared._Sunrise.Xenobiology.EntityEffects;

public sealed partial class SlimeCloak : EntityEffectBase<SlimeCloak>
{
    [DataField]
    public float Range;

    [DataField(required: true)]
    public TimeSpan Duration;

    [DataField]
    public float Chance = 1f;
}
