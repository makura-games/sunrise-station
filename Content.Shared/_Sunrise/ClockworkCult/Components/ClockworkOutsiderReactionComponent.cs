using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>Реакция предмета на чужака. Служебные предметы проверяют доступ в своих системах.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkOutsiderReactionComponent : Component
{
    [DataField(required: true)]
    public ClockworkReaction Reaction;

    [DataField] public EntProtoId ConfusionEffect = "StatusEffectConfusion";
    [DataField] public TimeSpan ConfusionDuration = TimeSpan.FromSeconds(20);
    [DataField] public TimeSpan JitterDuration = TimeSpan.FromSeconds(12);
    [DataField] public TimeSpan KnockdownDuration = TimeSpan.FromSeconds(10);
    [DataField] public TimeSpan StutterDuration = TimeSpan.FromSeconds(20);
    [DataField] public TimeSpan FlashDuration = TimeSpan.FromSeconds(4);
    [DataField] public float FlashStrength = 0.8f;

    [DataField] public ProtoId<DamageTypePrototype> DamageType = "Blunt";
    [DataField] public int Damage;
    [DataField] public int? MaxDamage;
    [DataField] public float FireStacks;

    public bool IsWearable => Reaction is ClockworkReaction.Buckler or ClockworkReaction.Robe
        or ClockworkReaction.Cuirass or ClockworkReaction.Helmet or ClockworkReaction.Treads
        or ClockworkReaction.Gauntlets or ClockworkReaction.Hood or ClockworkReaction.Visor;
}

public enum ClockworkReaction : byte
{
    Spear,
    Sword,
    Hammer,
    Shard,
    Slab,
    Buckler,
    Robe,
    Cuirass,
    Helmet,
    Treads,
    Gauntlets,
    Hood,
    Visor,
    Pinpointer,
}
