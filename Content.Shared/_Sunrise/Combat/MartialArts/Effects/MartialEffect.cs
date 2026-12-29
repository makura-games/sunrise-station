using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Effects;

[ImplicitDataDefinitionForInheritors]
public abstract partial class MartialEffect
{
    [DataField] public MartialSubject Subject;
    [DataField] public bool Required = true;
}

public sealed partial class MartialRunSet : MartialEffect
{
    [DataField(required: true)] public ProtoId<MartialEffectSetPrototype> Set;
}

public sealed partial class MartialApplyModifier : MartialEffect
{
    [DataField(required: true)] public ProtoId<MartialModifierPrototype> Modifier;
}

public sealed partial class MartialStaminaDamage : MartialEffect
{
    [DataField(required: true)] public MartialValue Amount = default!;
}

public sealed partial class MartialKnockdown : MartialEffect
{
    [DataField(required: true)] public float Duration;
    [DataField] public bool DropItems = true;
}

public sealed partial class MartialReleaseGrab : MartialEffect;

public sealed partial class MartialDamage : MartialEffect
{
    [DataField(required: true)] public ProtoId<DamageTypePrototype> DamageType;
    [DataField(required: true)] public MartialValue Amount = default!;
}
