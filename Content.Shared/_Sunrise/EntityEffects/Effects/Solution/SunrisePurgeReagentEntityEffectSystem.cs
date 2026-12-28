using System.Linq;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Solution;

/// <summary>Удаляет заданный реагент из растворов сущности и её кровотока.</summary>
/// <inheritdoc cref="EntityEffectSystem{T,TEffect}"/>
public sealed partial class SunrisePurgeReagentEntityEffectSystem : EntityEffectSystem<MetaDataComponent, SunrisePurgeReagent>
{
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [Dependency] private INetManager _net = default!;

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<SunrisePurgeReagent> args)
    {
        if (_net.IsClient)
            return;

        var removed = false;
        var reagent = args.Effect.Reagent;
        if (TryComp<BloodstreamComponent>(entity.Owner, out var blood))
        {
            removed |= Remove(blood.BloodSolution, reagent);
            removed |= Remove(blood.TemporarySolution, reagent);
            removed |= Remove(blood.MetabolitesSolution, reagent);
        }
        if (TryComp<SolutionManagerComponent>(entity.Owner, out var manager))
        {
            foreach (var (_, solution) in _solutions.EnumerateSolutions((entity.Owner, manager)))
                removed |= Remove(solution, reagent);
        }
        if (removed && args.Effect.Popup is { } popup)
            _popup.PopupEntity(Loc.GetString(popup), entity.Owner, entity.Owner);
    }

    private bool Remove(Entity<SolutionComponent>? solution, ProtoId<ReagentPrototype> reagent)
    {
        if (solution is not { } value)
            return false;
        // У вариантов одного реагента могут отличаться данные. Снятие меняет состав раствора.
        var removed = false;
        foreach (var portion in value.Comp.Solution.Contents.Where(x => x.Reagent.Prototype == reagent).ToArray())
            removed |= _solutions.RemoveReagent(value, portion) > 0;
        return removed;
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class SunrisePurgeReagent : EntityEffectBase<SunrisePurgeReagent>
{
    [DataField(required: true)]
    public ProtoId<ReagentPrototype> Reagent;

    [DataField]
    public LocId? Popup;

}
