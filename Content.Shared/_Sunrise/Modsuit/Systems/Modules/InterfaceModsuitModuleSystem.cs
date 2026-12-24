using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Interaction;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Открывает интерфейс модуля владельцу и закрывает его, когда модуль извлекают.
/// </summary>
public sealed partial class InterfaceModsuitModuleSystem : EntitySystem
{
    [Dependency] private SharedModsuitSystem _modsuit = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<InterfaceModsuitModuleComponent, ModsuitModuleUsedEvent>(OnUsed);
        SubscribeLocalEvent<InterfaceModsuitModuleComponent, ModsuitModuleRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<InterfaceModsuitModuleComponent, AccessibleOverrideEvent>(OnAccessibleOverride);
    }

    private void OnUsed(Entity<InterfaceModsuitModuleComponent> ent, ref ModsuitModuleUsedEvent args)
    {
        args.Handled = _ui.TryToggleUi(ent.Owner, ent.Comp.Key, args.Wearer);
    }

    private void OnRemoved(Entity<InterfaceModsuitModuleComponent> ent, ref ModsuitModuleRemovedEvent args)
    {
        _ui.CloseUi(ent.Owner, ent.Comp.Key);
    }

    private void OnAccessibleOverride(Entity<InterfaceModsuitModuleComponent> ent, ref AccessibleOverrideEvent args)
    {
        // Модуль спрятан внутри костюма, и обычная проверка доступа закрывала бы его окно сразу после открытия.
        if (!_modsuit.TryGetModsuit(ent.Owner, out var modsuit) || modsuit.Value.Comp.Wearer != args.User)
            return;

        args.Handled = true;
        args.Accessible = true;
    }
}
