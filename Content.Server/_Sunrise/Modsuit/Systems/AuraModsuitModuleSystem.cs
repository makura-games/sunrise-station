using Content.Server._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit;
using Content.Shared.Coordinates;

namespace Content.Server._Sunrise.Modsuit.Systems;

/// <summary>
/// Создаёт вокруг владельца костюма сущность модуля и убирает её вместе с выключением.
/// </summary>
public sealed partial class AuraModsuitModuleSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AuraModsuitModuleComponent, ModsuitModuleEnabledEvent>(OnEnabled);
        SubscribeLocalEvent<AuraModsuitModuleComponent, ModsuitModuleDisabledEvent>(OnDisabled);
        SubscribeLocalEvent<AuraModsuitModuleComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnEnabled(Entity<AuraModsuitModuleComponent> ent, ref ModsuitModuleEnabledEvent args)
    {
        QueueDel(ent.Comp.Aura);
        ent.Comp.Aura = SpawnAttachedTo(ent.Comp.Prototype, args.Wearer.ToCoordinates());
    }

    private void OnDisabled(Entity<AuraModsuitModuleComponent> ent, ref ModsuitModuleDisabledEvent args)
    {
        RemoveAura(ent);
    }

    private void OnShutdown(Entity<AuraModsuitModuleComponent> ent, ref ComponentShutdown args)
    {
        RemoveAura(ent);
    }

    private void RemoveAura(Entity<AuraModsuitModuleComponent> ent)
    {
        QueueDel(ent.Comp.Aura);
        ent.Comp.Aura = null;
    }
}
