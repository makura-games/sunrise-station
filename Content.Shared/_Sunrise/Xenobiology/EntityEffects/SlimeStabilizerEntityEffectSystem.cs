using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared._Sunrise.Xenobiology;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Xenobiology.EntityEffects;

/// <summary>
/// Снижает шанс митоза слайма пропорционально усвоенной дозе стабилизатора.
/// </summary>
public sealed partial class SlimeStabilizerEntityEffectSystem : EntityEffectSystem<SlimeComponent, SlimeStabilizer>
{
    protected override void Effect(Entity<SlimeComponent> entity, ref EntityEffectEvent<SlimeStabilizer> args)
    {
        var reduction = Math.Clamp(args.Scale, 0f, 1f);
        entity.Comp.MutationChance = FixedPoint2.New(entity.Comp.MutationChance.Float() * (1f - reduction));
        Dirty(entity);
    }
}

/// <inheritdoc cref="EntityEffect" />
public sealed partial class SlimeStabilizer : EntityEffectBase<SlimeStabilizer>
{
    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) =>
        Loc.GetString("entity-effect-guidebook-slime-stabilizer");
}
