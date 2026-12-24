using Content.Server._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit.Systems;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Server._Sunrise.Modsuit.Systems;

/// <summary>
/// Применяет модуль в ответ на удар по владельцу костюма.
/// </summary>
public sealed partial class ReactiveModsuitModuleSystem : EntitySystem
{
    [Dependency] private SharedModsuitSystem _modsuit = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ReactiveModsuitModuleComponent, ModsuitModuleRelayedEvent<AttackedEvent>>(OnAttacked);
    }

    private void OnAttacked(Entity<ReactiveModsuitModuleComponent> ent, ref ModsuitModuleRelayedEvent<AttackedEvent> args)
    {
        if (TryComp<ModsuitModuleComponent>(ent, out var module) && args.Modsuit.Comp.Wearer is { } wearer)
            _modsuit.TryUseModule(args.Modsuit, (ent, module), wearer, quiet: true);
    }
}
