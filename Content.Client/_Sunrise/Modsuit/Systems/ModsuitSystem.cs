using Content.Shared._Sunrise.Modsuit;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit.Systems;

namespace Content.Client._Sunrise.Modsuit.Systems;

/// <summary>
/// Обновляет интерфейсы и вид костюма, когда приходит состояние блока, его деталей или модулей.
/// </summary>
public sealed partial class ModsuitSystem : SharedModsuitSystem
{
    [Dependency] private SharedUserInterfaceSystem _userInterface = default!;

    public override void Initialize()
    {
        base.Initialize();

        InitializeVisuals();
        InitializeAlerts();

        SubscribeLocalEvent<ModsuitComponent, AfterAutoHandleStateEvent>(OnModsuitState);
        SubscribeLocalEvent<ModsuitPartComponent, AfterAutoHandleStateEvent>(OnPartState);
        SubscribeLocalEvent<ModsuitModuleComponent, AfterAutoHandleStateEvent>(OnModuleState);
    }

    private void OnModsuitState(Entity<ModsuitComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateUi(ent);
    }

    private void OnPartState(Entity<ModsuitPartComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _item.VisualsChanged(ent);

        if (TryComp<ModsuitComponent>(ent.Comp.Modsuit, out var modsuit))
            UpdateUi((ent.Comp.Modsuit.Value, modsuit));
    }

    private void OnModuleState(Entity<ModsuitModuleComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryGetModsuit(ent.AsNullable(), out var modsuit))
            return;

        _item.VisualsChanged(GetAnchor(modsuit.Value, ent));
        UpdateUi(modsuit.Value);
    }

    protected override void UpdateUi(Entity<ModsuitComponent> ent)
    {
        // Включение и выключение костюма сразу видно по оповещению, без ожидания следующего обновления.
        _nextAlertUpdate = 0f;

        if (_userInterface.TryGetOpenUi(ent.Owner, ModsuitUiKey.Panel, out var panel))
            panel.Update();

        if (_userInterface.TryGetOpenUi(ent.Owner, ModsuitUiKey.QuickMenu, out var menu))
            menu.Update();
    }
}
