using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Trigger.Systems;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Связывает применение модуля с системой триггеров.
/// </summary>
public sealed partial class TriggerOnModsuitModuleUseSystem : EntitySystem
{
    [Dependency] private TriggerSystem _trigger = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TriggerOnModsuitModuleUseComponent, ModsuitModuleUsedEvent>(OnUsed);
    }

    private void OnUsed(Entity<TriggerOnModsuitModuleUseComponent> ent, ref ModsuitModuleUsedEvent args)
    {
        _trigger.Trigger(ent, args.Wearer, ent.Comp.KeyOut);
        args.Handled = true;
    }
}
