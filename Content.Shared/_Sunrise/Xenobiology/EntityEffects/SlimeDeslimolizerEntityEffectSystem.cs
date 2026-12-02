using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared._Sunrise.Xenobiology;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Xenobiology.EntityEffects;

/// <summary>
/// Повышает шанс мутации слайма пропорционально усвоенной дозе деслаймолизатора.
/// </summary>
public sealed partial class SlimeDeslimolizerEntityEffectSystem : EntityEffectSystem<SlimeComponent, SlimeDeslimolizer>
{
    protected override void Effect(Entity<SlimeComponent> entity, ref EntityEffectEvent<SlimeDeslimolizer> args)
    {
        var bonus = SlimeDeslimolizer.CalculateBonus(
            entity.Comp.SlimeDeslimolizerMutationBonus,
            FixedPoint2.New(Math.Max(args.Scale, 0f)),
            args.Effect.MutationChanceIncreasePerUnit,
            args.Effect.MaxMutationChanceIncrease);

        if (bonus <= FixedPoint2.Zero)
            return;

        entity.Comp.SlimeDeslimolizerMutationBonus += bonus;
        entity.Comp.MutationChance += bonus;
        Dirty(entity);
    }
}

/// <inheritdoc cref="EntityEffect" />
public sealed partial class SlimeDeslimolizer : EntityEffectBase<SlimeDeslimolizer>
{
    /// <summary>
    /// Прибавка к шансу мутации за единицу усвоенного реагента.
    /// </summary>
    [DataField]
    public FixedPoint2 MutationChanceIncreasePerUnit = FixedPoint2.New(0.25f);

    /// <summary>
    /// Максимальная суммарная прибавка к шансу мутации от этого реагента.
    /// </summary>
    [DataField]
    public FixedPoint2 MaxMutationChanceIncrease = FixedPoint2.New(0.25f);

    public static FixedPoint2 CalculateBonus(FixedPoint2 currentBonus, FixedPoint2 dose, FixedPoint2 increasePerUnit, FixedPoint2 maximumBonus)
    {
        var remainingBonus = FixedPoint2.Max(FixedPoint2.Zero, maximumBonus - currentBonus);
        var doseBonus = FixedPoint2.Max(FixedPoint2.Zero, dose) * FixedPoint2.Max(FixedPoint2.Zero, increasePerUnit);
        return FixedPoint2.Min(remainingBonus, doseBonus);
    }

    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) =>
        Loc.GetString("entity-effect-guidebook-slime-deslimolizer");
}
