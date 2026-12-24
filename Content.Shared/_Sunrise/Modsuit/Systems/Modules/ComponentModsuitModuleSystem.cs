using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Добавляет и снимает компоненты вместе с включением модуля, не трогая то, что было у цели до него.
/// </summary>
public sealed partial class ComponentModsuitModuleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ComponentModsuitModuleComponent, ModsuitModuleEnabledEvent>(OnEnabled);
        SubscribeLocalEvent<ComponentModsuitModuleComponent, ModsuitModuleDisabledEvent>(OnDisabled);
    }

    private void OnEnabled(Entity<ComponentModsuitModuleComponent> ent, ref ModsuitModuleEnabledEvent args)
    {
        // При повторном предсказании часть изменений уже на месте, и новый список вышел бы неполным.
        if (_timing.IsFirstTimePredicted)
        {
            ent.Comp.RemovedFromPart = Filter(args.Anchor, ent.Comp.SuppressedComponents, present: true);
            ent.Comp.AddedToPart = Filter(args.Anchor, ent.Comp.PartComponents, present: false);
            ent.Comp.AddedToWearer = Filter(args.Wearer, ent.Comp.WearerComponents, present: false);
        }

        EntityManager.RemoveComponents(args.Anchor, ent.Comp.RemovedFromPart);
        EntityManager.AddComponents(args.Anchor, ent.Comp.AddedToPart);
        EntityManager.AddComponents(args.Wearer, ent.Comp.AddedToWearer);
    }

    private void OnDisabled(Entity<ComponentModsuitModuleComponent> ent, ref ModsuitModuleDisabledEvent args)
    {
        if (!TerminatingOrDeleted(args.Anchor))
        {
            EntityManager.RemoveComponents(args.Anchor, ent.Comp.AddedToPart);
            EntityManager.AddComponents(args.Anchor, ent.Comp.RemovedFromPart);
        }

        if (!TerminatingOrDeleted(args.Wearer))
            EntityManager.RemoveComponents(args.Wearer, ent.Comp.AddedToWearer);
    }

    /// <summary>
    /// Отбирает из набора компоненты, которые у цели уже есть, или, наоборот, которых у неё нет.
    /// </summary>
    private ComponentRegistry Filter(EntityUid target, ComponentRegistry registry, bool present)
    {
        var result = new ComponentRegistry();

        foreach (var (name, entry) in registry)
        {
            if (HasComp(target, entry.Component.GetType()) == present)
                result.Add(name, entry);
        }

        return result;
    }
}
