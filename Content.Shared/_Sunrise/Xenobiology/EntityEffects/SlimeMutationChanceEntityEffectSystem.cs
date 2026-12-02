using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared._Sunrise.Xenobiology;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Xenobiology.EntityEffects;

/// <summary>
/// Применяет суммарное изменение шанса мутации от стабилизатора и дестабилизатора.
/// </summary>
public sealed partial class SlimeMutationChanceEntityEffectSystem : EntityEffectSystem<SlimeComponent, SlimeMutationChance>
{
    private readonly Dictionary<EntityUid, FixedPoint2> _pendingChanges = new();

    protected override void Effect(Entity<SlimeComponent> entity, ref EntityEffectEvent<SlimeMutationChance> args)
    {
        var dose = FixedPoint2.New(Math.Max(args.Scale, 0f));
        var change = dose * args.Effect.MutationChanceChangePerUnit;
        if (change == FixedPoint2.Zero)
            return;

        _pendingChanges[entity.Owner] = _pendingChanges.GetValueOrDefault(entity.Owner) + change;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        foreach (var (uid, pendingChange) in _pendingChanges)
        {
            if (!TryComp<SlimeComponent>(uid, out var slime))
                continue;

            var (modifier, chance) = SlimeMutationChance.CalculateAdjustment(
                slime.SlimeMutationChanceModifier,
                slime.MutationChance,
                pendingChange);

            if (modifier == slime.SlimeMutationChanceModifier && chance == slime.MutationChance)
                continue;

            slime.SlimeMutationChanceModifier = modifier;
            slime.MutationChance = chance;
            Dirty(uid, slime);
        }

        _pendingChanges.Clear();
    }
}

/// <inheritdoc cref="EntityEffect" />
public sealed partial class SlimeMutationChance : EntityEffectBase<SlimeMutationChance>
{
    /// <summary>
    /// Изменение шанса мутации за единицу усвоенного реагента.
    /// </summary>
    [DataField]
    public FixedPoint2 MutationChanceChangePerUnit = FixedPoint2.New(0.25f);

    public static (FixedPoint2 Modifier, FixedPoint2 Chance) CalculateAdjustment(
        FixedPoint2 currentModifier,
        FixedPoint2 currentChance,
        FixedPoint2 pendingChange)
    {
        var maximumModifier = FixedPoint2.New(0.25f);
        var modifier = FixedPoint2.Clamp(currentModifier + pendingChange, -maximumModifier, maximumModifier);
        var change = modifier - currentModifier;
        var chance = FixedPoint2.Clamp(currentChance + change, FixedPoint2.Zero, FixedPoint2.New(1));
        return (modifier, chance);
    }

    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) =>
        Loc.GetString("entity-effect-guidebook-slime-mutation-chance",
            ("amount", MutationChanceChangePerUnit.Float() * 100f));
}
