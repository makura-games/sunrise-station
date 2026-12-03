using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Transform;

/// <summary>Разбирает разрушаемую сущность со штатным дропом и настраиваемым подавлением взрывов.</summary>
public sealed partial class SunriseDismantle : EntityEffectBase<SunriseDismantle>
{
    [DataField] public bool RequireBlocking;
    [DataField] public bool SuppressExplosions = true;
    [DataField] public bool PreserveDrops = true;
    [DataField] public bool EmptyContainersBeforeDestruction = true;
    [DataField] public EntProtoId? Effect;
}
