using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared._Sunrise.Xenobiology;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Xenobiology.EntityEffects;

/// <summary>
/// Снижает вероятность мутации слайма при делении пропорционально усвоенной дозе стабилизатора.
/// </summary>
public sealed partial class SlimeStabilizerEntityEffectSystem : EntityEffectSystem<SlimeComponent, SlimeStabilizer>
{
    protected override void Effect(Entity<SlimeComponent> entity, ref EntityEffectEvent<SlimeStabilizer> args)
    {
        // Учитываем суммарно не более одной единицы стабилизатора за всё время.
        var oldDose = entity.Comp.SlimeStabilizerDose;
        var totalDose = FixedPoint2.Min(FixedPoint2.New(1), oldDose + FixedPoint2.New(Math.Clamp(args.Scale, 0f, 1f)));
        var dose = totalDose - oldDose;
        entity.Comp.SlimeStabilizerDose = totalDose;
        entity.Comp.MutationChance = FixedPoint2.Max(FixedPoint2.Zero, entity.Comp.MutationChance - dose);
        Dirty(entity);
    }
}

/// <inheritdoc cref="EntityEffect" />
public sealed partial class SlimeStabilizer : EntityEffectBase<SlimeStabilizer>
{
    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) =>
        Loc.GetString("entity-effect-guidebook-slime-stabilizer");
}
