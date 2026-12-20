using Content.Client.Lobby;
using Content.Shared._Sunrise.SponsorInventory;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;

namespace Content.Client._Sunrise.SponsorInventory;

/// <summary>
/// Управляет окном спонсорского инвентаря в лобби.
/// </summary>
public sealed partial class InventoryUIController : UIController, IOnStateEntered<LobbyState>, IOnStateExited<LobbyState>
{
    [Dependency] private IClientPreferencesManager _preferences = default!;

    [UISystemDependency] private readonly SunriseInventorySystem _sponsorInventory = default!;

    private InventoryWindow? _window;

    /// <summary>
    /// Открывает инвентарь для выбранного в лобби персонажа.
    /// </summary>
    public void Open()
    {
        _sponsorInventory.RequestInitialData();
        EnsureWindow();
        RefreshWindow();

        if (_window is { IsOpen: true })
            return;

        _window?.OpenCentered();
    }

    public void OnStateEntered(LobbyState state)
    {
        _sponsorInventory.InventoryDataChanged += OnInventoryDataChanged;
        _sponsorInventory.RequestInitialData();
    }

    public void OnStateExited(LobbyState state)
    {
        _sponsorInventory?.InventoryDataChanged -= OnInventoryDataChanged;
        CloseWindow();
    }

    private void OnInventoryDataChanged()
    {
        UIManager.GetUIController<LobbyUIController>().RefreshSponsorInventoryPreviews();
    }

    private void EnsureWindow()
    {
        if (_window != null)
            return;

        _window = UIManager.CreateWindow<InventoryWindow>();
        _window.OnSaveRequested += SaveProfile;
        _window.OnPetSelected += SelectPet;
    }

    private void RefreshWindow()
    {
        if (_window == null || _preferences.Preferences == null)
            return;

        var selectedSlot = _preferences.Preferences.SelectedCharacterIndex;
        _window.SetProfile(
            _preferences.Preferences.SelectedCharacter as HumanoidCharacterProfile,
            selectedSlot,
            _sponsorInventory.GetInventoryProfile(selectedSlot));
    }

    private void SaveProfile(HumanoidCharacterProfile profile, int slot, SunriseInventoryProfile inventoryProfile)
    {
        _sponsorInventory.SetInventoryProfile(slot, inventoryProfile);
        _preferences.UpdateCharacter(MergeLoadouts(profile, slot), slot);
        UIManager.GetUIController<LobbyUIController>().ReloadCharacterSetup();
        RefreshWindow();
    }

    /// <summary>
    /// Переносит role loadouts из окна в актуальный профиль слота: окно держит клон с момента открытия,
    /// и сохранение целиком откатило бы правки, сделанные за это время в редакторе персонажа.
    /// </summary>
    private HumanoidCharacterProfile MergeLoadouts(HumanoidCharacterProfile edited, int slot)
    {
        if (_preferences.Preferences?.Characters.TryGetValue(slot, out var current) != true ||
            current is not HumanoidCharacterProfile merged)
        {
            return edited;
        }

        foreach (var loadout in edited.Loadouts.Values)
        {
            merged = merged.WithLoadout(loadout);
        }

        return merged;
    }

    private void SelectPet(string? petSelection)
    {
        _sponsorInventory.SelectPet(petSelection);
        _window?.RefreshPets();
    }

    private void CloseWindow()
    {
        if (_window == null)
            return;

        _window.OnSaveRequested -= SaveProfile;
        _window.OnPetSelected -= SelectPet;
        _window.DetachExternalSubscriptions();
        _window.Close();
        _window = null;
    }
}
