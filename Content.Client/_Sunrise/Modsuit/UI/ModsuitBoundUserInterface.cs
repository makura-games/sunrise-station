using Content.Shared._Sunrise.Modsuit;
using Content.Shared._Sunrise.Modsuit.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._Sunrise.Modsuit.UI;

/// <summary>
/// Связывает панель управления с костюмом. Панель читает компоненты костюма, отдельного состояния у интерфейса нет.
/// </summary>
[UsedImplicitly]
public sealed class ModsuitBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private ModsuitWindow? _window;

    protected override void Open()
    {
        base.Open();

        if (!EntMan.TryGetComponent<ModsuitComponent>(Owner, out var modsuit))
            return;

        _window = this.CreateWindow<ModsuitWindow>();
        _window.SetSuit((Owner, modsuit));

        _window.PartPressed += slot => SendPredictedMessage(new ModsuitTogglePartMessage(slot));
        _window.DeployPressed += () => SendPredictedMessage(new ModsuitToggleDeployMessage());
        _window.ActivatePressed += () => SendPredictedMessage(new ModsuitToggleActiveMessage());
        _window.PowerSlotPressed += slot => SendPredictedMessage(new ModsuitPowerSlotMessage(slot));
        _window.InstallPressed += () => SendPredictedMessage(new ModsuitInstallModuleMessage());

        _window.ModuleInfo.UsePressed += module => SendPredictedMessage(new ModsuitActivateModuleMessage(EntMan.GetNetEntity(module)));
        _window.ModuleInfo.PinPressed += module => SendPredictedMessage(new ModsuitPinModuleMessage(EntMan.GetNetEntity(module)));
        _window.ModuleInfo.EjectPressed += module => SendPredictedMessage(new ModsuitEjectModuleMessage(EntMan.GetNetEntity(module)));
    }

    public override void Update()
    {
        base.Update();

        _window?.Refresh();
    }
}
