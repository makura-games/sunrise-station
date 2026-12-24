using Content.Shared._Sunrise.Modsuit.Components.Modules;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Меняет время герметизации деталей костюма.
/// </summary>
public sealed partial class SealDelayModsuitModuleSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SealDelayModsuitModuleComponent, ModsuitGetSealDelayEvent>(OnGetSealDelay);
    }

    private void OnGetSealDelay(Entity<SealDelayModsuitModuleComponent> ent, ref ModsuitGetSealDelayEvent args)
    {
        args.Delay *= ent.Comp.Modifier;
    }
}
