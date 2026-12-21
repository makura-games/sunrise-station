using Content.Server._Sunrise.Research.Components;
using Content.Shared._Sunrise.Research;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.NameModifier.EntitySystems;
using Content.Shared.Repairable;
using Content.Shared.Research.Prototypes;
using Content.Shared.Research.TechnologyDisk.Components;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Research.Systems;

public sealed partial class PirateResearchDataSiphonSystem
{
    [Dependency] private NameModifierSystem _nameModifier = default!;
    [Dependency] private DamageableSystem _damageable = default!;

    private static readonly EntProtoId TechnologyDiskPrototype = "TechnologyDisk";

    private void InitializeRepair()
    {
#pragma warning disable CS0618 // DamageChangedEvent сообщает об изменении общего урона.
        SubscribeLocalEvent<PirateResearchDataSiphonComponent, DamageChangedEvent>(OnDamageChanged);
#pragma warning restore CS0618
        SubscribeLocalEvent<PirateResearchDataSiphonComponent, RepairedEvent>(OnRepaired);
        SubscribeLocalEvent<PirateResearchDataSiphonComponent, InteractUsingEvent>(OnInteractUsing);
    }

    /// <summary>
    /// Transitions the siphon into its persistent destroyed state and returns stolen recipes.
    /// </summary>
    public void BreakSiphon(Entity<PirateResearchDataSiphonComponent> siphon)
    {
        if (HasComp<BrokenPirateResearchDataSiphonComponent>(siphon))
            return;

        Deactivate(siphon, startCooldown: false);
        EnsureComp<BrokenPirateResearchDataSiphonComponent>(siphon);
        RemComp<PirateResearchDataSiphonAwaitingPaymentComponent>(siphon);
        _appearance.SetData(siphon,
            PirateResearchDataSiphonVisuals.State,
            PirateResearchDataSiphonVisualState.Destroyed);
        ReturnPendingTechnologies(siphon);
    }

    /// <summary>
    /// Checks whether a credit stack can complete the siphon's current repair.
    /// </summary>
    public bool CanPayRepair(
        Entity<PirateResearchDataSiphonComponent> siphon,
        Entity<StackComponent?> cash,
        EntityUid user,
        bool quiet = false)
    {
        if (!Resolve(cash, ref cash.Comp) ||
            !HasComp<BrokenPirateResearchDataSiphonComponent>(siphon) ||
            !HasComp<PirateResearchDataSiphonAwaitingPaymentComponent>(siphon) ||
            cash.Comp.StackTypeId != siphon.Comp.RewardStack ||
            siphon.Comp.RepairPrices.Length == 0)
        {
            return false;
        }

        return cash.Comp.Count >= GetRepairPrice(siphon.Comp);
    }

    /// <summary>
    /// Consumes the current service fee and fully restores a physically repaired siphon.
    /// </summary>
    public bool TryPayRepair(
        Entity<PirateResearchDataSiphonComponent> siphon,
        Entity<StackComponent?> cash,
        EntityUid user)
    {
        if (!CanPayRepair(siphon, cash, user) || !Resolve(cash, ref cash.Comp))
            return false;

        var price = GetRepairPrice(siphon.Comp);
        if (!_stack.TryUse(cash, price))
            return false;

        siphon.Comp.CompletedRepairs++;
        RemComp<BrokenPirateResearchDataSiphonComponent>(siphon);
        RemComp<PirateResearchDataSiphonAwaitingPaymentComponent>(siphon);
        RemComp<PirateResearchDataSiphonCooldownComponent>(siphon);
        _appearance.SetData(siphon,
            PirateResearchDataSiphonVisuals.State,
            PirateResearchDataSiphonVisualState.Off);
        return true;
    }

#pragma warning disable CS0618 // DamageChangedEvent сообщает об изменении общего урона.
    private void OnDamageChanged(Entity<PirateResearchDataSiphonComponent> siphon, ref DamageChangedEvent args)
#pragma warning restore CS0618
    {
#pragma warning disable CS0618 // В текущем API нет актуальной замены для общего урона.
        var totalDamage = _damageable.GetTotalDamage((siphon, args.Damageable));
#pragma warning restore CS0618
        if (totalDamage < siphon.Comp.DamageThreshold)
            return;

        BreakSiphon(siphon);
    }

    private void OnRepaired(Entity<PirateResearchDataSiphonComponent> siphon, ref RepairedEvent args)
    {
        if (!HasComp<BrokenPirateResearchDataSiphonComponent>(siphon))
            return;

        EnsureComp<PirateResearchDataSiphonAwaitingPaymentComponent>(siphon);
        _appearance.SetData(siphon,
            PirateResearchDataSiphonVisuals.State,
            PirateResearchDataSiphonVisualState.Destroyed);
    }

    private void OnInteractUsing(Entity<PirateResearchDataSiphonComponent> siphon, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<StackComponent>(args.Used, out var stack))
            return;

        args.Handled = TryPayRepair(siphon, (args.Used, stack), args.User);
    }

    private int GetRepairPrice(PirateResearchDataSiphonComponent siphon)
    {
        var index = Math.Min(siphon.CompletedRepairs, siphon.RepairPrices.Length - 1);
        return siphon.RepairPrices[index];
    }

    private void ReturnPendingTechnologies(Entity<PirateResearchDataSiphonComponent> siphon)
    {
        var pending = new List<ProtoId<TechnologyPrototype>>(siphon.Comp.PendingTechnologyReturns);
        foreach (var technologyId in pending)
        {
            if (!ProtoMan.TryIndex(technologyId, out var technology) || technology.RecipeUnlocks.Count == 0)
            {
                siphon.Comp.PendingTechnologyReturns.Remove(technologyId);
                continue;
            }

            var disk = Spawn(TechnologyDiskPrototype, Transform(siphon).Coordinates);
            if (!TryComp<TechnologyDiskComponent>(disk, out var diskComponent))
                continue;

            diskComponent.Recipes = new List<ProtoId<LatheRecipePrototype>>(technology.RecipeUnlocks);
            diskComponent.Tier = technology.Tier;
            diskComponent.Discipline = technology.Discipline;
            Dirty(disk, diskComponent);
            _nameModifier.RefreshNameModifiers(disk);
            siphon.Comp.PendingTechnologyReturns.Remove(technologyId);
        }
    }
}
