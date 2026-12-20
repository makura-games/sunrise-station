using Content.Shared.EntityEffects;
using Content.Shared.Physics;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Transform;

/// <summary>Разбирает разрушаемую сущность со штатным дропом и настраиваемым подавлением взрывов.</summary>
public sealed partial class SunriseDismantle : EntityEffectBase<SunriseDismantle>
{
    [DataField] public bool RequireBlocking;

    /// <summary>Ограничивает разбор закреплёнными преградами высотой со стену или дверь.</summary>
    [DataField] public bool RequireStructuralBarrier;

    public static bool IsStructuralBarrier(int layer)
    {
        return (layer & (int) (CollisionGroup.Impassable | CollisionGroup.HighImpassable)) != 0;
    }

    [DataField] public bool SuppressExplosions = true;
    [DataField] public bool PreserveDrops = true;
    [DataField] public bool EmptyContainersBeforeDestruction = true;
    [DataField] public EntProtoId? Effect;
}
