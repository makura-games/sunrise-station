using Content.Client.Lobby;
using Content.Shared._Sunrise.Pets;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Sponsor;

public sealed partial class SponsorWindowUIController : UIController, IOnStateEntered<LobbyState>, IOnStateExited<LobbyState>
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    private SponsorWindow? _window;
    private bool _enabled;
    private bool _petPreviewWarmedUp;

    public void OnStateEntered(LobbyState state)
    {
        _config.OnValueChanged(SunriseCCVars.SponsorWindowEnabled, OnWindowEnabledChanged, true);
    }

    public void OnStateExited(LobbyState state)
    {
        _config.UnsubValueChanged(SunriseCCVars.SponsorWindowEnabled, OnWindowEnabledChanged);
        OnWindowEnabledChanged(false);
    }

    private void OnWindowEnabledChanged(bool enabled)
    {
        _enabled = enabled;
        if (!enabled)
        {
            _window?.EndLobbyWarmUp();
            _window?.Close();
            return;
        }

        WarmUpPetPreview();
        EnsureWindow().BeginLobbyWarmUp();
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        // Контроллер ведёт одну очередь до открытия и после него.
        if (_enabled && _window is { Disposed: false } window)
            window.ProcessStoreCatalogBuild();
    }

    public void OpenWindow()
    {
        if (!_enabled)
            return;

        var window = EnsureWindow();
        window.OpenCentered();
        window.MoveToFront();
    }

    public void ToggleWindow()
    {
        if (_window is { IsOpen: true } window)
            window.Close();
        else
            OpenWindow();
    }

    // Первый спавн моба в клиенте стоит сотни миллисекунд, поэтому платим его на загрузке лобби, а не на карточке питомца в магазине.
    private void WarmUpPetPreview()
    {
        if (_petPreviewWarmedUp)
            return;

        _petPreviewWarmedUp = true;
        foreach (var pet in _prototype.EnumeratePrototypes<PetSelectionPrototype>())
        {
            if (!_prototype.HasIndex(pet.PetEntity))
                continue;

            _entity.DeleteEntity(_entity.SpawnEntity(pet.PetEntity, MapCoordinates.Nullspace));
            return;
        }
    }

    private SponsorWindow EnsureWindow()
    {
        if (_window is { Disposed: false })
            return _window;

        _window = _ui.CreateWindow<SponsorWindow>();
        return _window;
    }
}
