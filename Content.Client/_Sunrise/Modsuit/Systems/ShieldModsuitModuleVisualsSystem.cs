using Content.Shared._Sunrise.Modsuit;
using Content.Shared._Sunrise.Modsuit.Components.Modules;

namespace Content.Client._Sunrise.Modsuit.Systems;

/// <summary>
/// Прячет поле щита на владельце костюма, пока щит перезаряжается.
/// </summary>
public sealed partial class ShieldModsuitModuleVisualsSystem : EntitySystem
{
    [Dependency] private ModsuitSystem _modsuit = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RechargingModsuitShieldComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<RechargingModsuitShieldComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<RechargingModsuitShieldComponent, ModsuitModuleGetVisualsEvent>(OnGetVisuals);
    }

    private void OnStartup(Entity<RechargingModsuitShieldComponent> ent, ref ComponentStartup args)
    {
        _modsuit.RefreshModuleVisuals(ent.Owner);
    }

    private void OnShutdown(Entity<RechargingModsuitShieldComponent> ent, ref ComponentShutdown args)
    {
        _modsuit.RefreshModuleVisuals(ent.Owner);
    }

    private void OnGetVisuals(Entity<RechargingModsuitShieldComponent> ent, ref ModsuitModuleGetVisualsEvent args)
    {
        // Снятая метка перерисовывает костюм раньше, чем исчезнет сама.
        if (ent.Comp.LifeStage < ComponentLifeStage.Stopping)
            args.Active = false;
    }
}
