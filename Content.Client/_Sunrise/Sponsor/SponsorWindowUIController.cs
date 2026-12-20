using Content.Client.Lobby;
using Content.Shared._Sunrise.Pets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Sponsor;

public sealed partial class SponsorWindowUIController : UIController, IOnStateEntered<LobbyState>, IOnStateExited<LobbyState>
{
    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    private SponsorWindow? _window;
    private bool _petPreviewWarmedUp;

    public void OnStateEntered(LobbyState state)
    {
        WarmUpPetPreview();
        EnsureWindow().BeginLobbyWarmUp();
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        // Контроллер ведёт одну очередь до открытия и после него.
        if (_window is { Disposed: false } window)
            window.ProcessStoreCatalogBuild();
    }

    public void OnStateExited(LobbyState state)
    {
        _window?.EndLobbyWarmUp();
        _window?.Close();
    }

    public void OpenWindow()
    {
        var window = EnsureWindow();

        window.OpenCentered();
        window.MoveToFront();
    }

    public void ToggleWindow()
    {
        var window = EnsureWindow();

        if (window.IsOpen)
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
