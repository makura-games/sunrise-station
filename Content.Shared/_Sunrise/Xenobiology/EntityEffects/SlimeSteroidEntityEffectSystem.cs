using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared._Sunrise.Xenobiology;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Xenobiology.EntityEffects;

/// <summary>
/// Увеличивает выход экстракта слайма пропорционально усвоенной дозе слайм-стероида.
/// </summary>
public sealed partial class SlimeSteroidEntityEffectSystem : EntityEffectSystem<SlimeComponent, SlimeSteroid>
{
    protected override void Effect(Entity<SlimeComponent> entity, ref EntityEffectEvent<SlimeSteroid> args)
    {
        entity.Comp.SlimeSteroidDoseRemainder += FixedPoint2.New(Math.Max(args.Scale, 0f));

        var wholeExtracts = (int) MathF.Floor(entity.Comp.SlimeSteroidDoseRemainder.Float());
        if (wholeExtracts > 0)
        {
            entity.Comp.SlimeSteroidAmount += wholeExtracts;
            entity.Comp.SlimeSteroidDoseRemainder -= FixedPoint2.New(wholeExtracts);
        }

        Dirty(entity);
    }
}

/// <inheritdoc cref="EntityEffect" />
public sealed partial class SlimeSteroid : EntityEffectBase<SlimeSteroid>
{
    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) =>
        Loc.GetString("entity-effect-guidebook-slime-steroid");
}
