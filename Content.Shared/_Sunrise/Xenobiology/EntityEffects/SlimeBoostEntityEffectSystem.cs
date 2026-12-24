using Content.Shared.EntityEffects;
using Content.Shared._Sunrise.Xenobiology;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Xenobiology.EntityEffects;

/// <summary>
/// Увеличивает количество потомков слайма при делении.
/// </summary>
public sealed partial class SlimeBoostEntityEffectSystem : EntityEffectSystem<SlimeComponent, SlimeBoost>
{
    protected override void Effect(Entity<SlimeComponent> entity, ref EntityEffectEvent<SlimeBoost> args)
    {
        if (entity.Comp.SplitAmountOverride == args.Effect.OffspringAmount)
            return;

        entity.Comp.SplitAmountOverride = args.Effect.OffspringAmount;
        Dirty(entity);
    }
}

/// <inheritdoc cref="EntityEffect" />
public sealed partial class SlimeBoost : EntityEffectBase<SlimeBoost>
{
    /// <summary>
    /// Количество потомков слайма после применения слаймобуста.
    /// </summary>
    [DataField]
    public int OffspringAmount = 5;

    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) =>
        Loc.GetString("entity-effect-guidebook-slime-boost", ("offspringAmount", OffspringAmount));
}
