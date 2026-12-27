using Content.Client.UserInterface.Controls;
using Content.Shared._Starlight.Weapons.Gunnery;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.XAML;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.Client._Starlight.Weapons.Gunnery;

public sealed class GunneryConsoleWindow : FancyWindow
{
    // ── Callbacks to BUI ───────────────────────────────────────────────────

    /// <summary>Invoked when the player starts firing a cannon. Args: (cannon entity, world target).</summary>
    public Action<NetEntity, EntityCoordinates>? OnFireStarted;

    /// <summary>Invoked continuously while player steers a guided projectile.</summary>
    public Action<EntityCoordinates>? OnGuidanceUpdate;

    // ── Controls ───────────────────────────────────────────────────────────

    private readonly GunneryRadarControl _radarControl;
    private readonly ItemList _cannonList;
    private readonly Label _statusLabel;
    private readonly Label _guidanceLabel;

    // ── Cannon list state ──────────────────────────────────────────────────

    private List<CannonBlipData> _cannons = new();
    // Sunrise added start - фильтрация списка вооружения
    private readonly List<CannonBlipData> _visibleCannons = new();
    private readonly CheckBox _filterEnergy;
    private readonly CheckBox _filterRocket;
    private readonly CheckBox _filterBallistic;
    private readonly CheckBox _filterUnknown;
    // Sunrise added end

    public GunneryConsoleWindow()
    {
        RobustXamlLoader.Load(this);

        _radarControl  = FindControl<GunneryRadarControl>("RadarControl");
        _cannonList    = FindControl<ItemList>("CannonList");
        _statusLabel   = FindControl<Label>("StatusLabel");
        _guidanceLabel = FindControl<Label>("GuidanceLabel");
        // Sunrise added start - фильтрация списка вооружения
        _filterEnergy = FindControl<CheckBox>("FilterEnergy");
        _filterRocket = FindControl<CheckBox>("FilterRocket");
        _filterBallistic = FindControl<CheckBox>("FilterBallistic");
        _filterUnknown = FindControl<CheckBox>("FilterUnknown");
        _filterEnergy.OnToggled += _ => RebuildCannonList();
        _filterRocket.OnToggled += _ => RebuildCannonList();
        _filterBallistic.OnToggled += _ => RebuildCannonList();
        _filterUnknown.OnToggled += _ => RebuildCannonList();
        // Sunrise added end

        // Wire radar-control callbacks to window-level callbacks.
        _radarControl.OnFireStarted    = (cannon, target) => OnFireStarted?.Invoke(cannon, target);
        _radarControl.OnGuidanceUpdate = target => OnGuidanceUpdate?.Invoke(target);

        // Sync cannon-list selection to radar control.
        _radarControl.OnSelectionChanged = () =>
        {
            SyncListSelectionToRadarSelection();
            UpdateStatus();
        };

        _cannonList.SelectMode = ItemList.ItemListSelectMode.Multiple;
        _cannonList.OnItemSelected   += OnListItemSelected;
        _cannonList.OnItemDeselected += OnListItemDeselected;
    }

    // ── Update state ───────────────────────────────────────────────────────

    public void UpdateState(GunneryConsoleBoundUserInterfaceState state)
    {
        _radarControl.UpdateState(state);
        _cannons = state.Cannons;

        RebuildCannonList(); // Sunrise edit - фильтрация списка вооружения

        // Guidance indicator.
        _guidanceLabel.Text = state.TrackedGuidedProjectile != null
            ? Loc.GetString("gunnery-guidance-active")
            : string.Empty;

        UpdateStatus();
        // Sunrise added start - сообщаем об отсутствии сервера управления огнём
        if (!state.HasServer)
            _statusLabel.Text = Loc.GetString("gunnery-no-server");
        // Sunrise added end
    }

    // Sunrise added start - фильтрация списка вооружения
    private void RebuildCannonList()
    {
        _visibleCannons.Clear();
        _cannonList.Clear();
        foreach (var cannon in _cannons)
        {
            var visible = cannon.Category switch
            {
                GunneryCategory.Energy => _filterEnergy.Pressed,
                GunneryCategory.Rocket => _filterRocket.Pressed,
                GunneryCategory.Ballistic => _filterBallistic.Pressed,
                _ => _filterUnknown.Pressed,
            };
            if (!visible)
                continue;

            _visibleCannons.Add(cannon);
            var label = cannon.CooldownSeconds > 0f
                ? $"{cannon.Name} [{cannon.CooldownSeconds:F1}s]"
                : cannon.Name;
            // Sunrise added start - отображение боезапаса
            if (!cannon.HasAmmo)
                label += $" [{Loc.GetString("gunnery-no-ammo")}]";
            // Sunrise added end
            _cannonList.AddItem(label);
        }

        // Restore list selection from radar control.
        SyncListSelectionToRadarSelection();
    }
    // Sunrise added end

    // ── Helpers ────────────────────────────────────────────────────────────

    private void OnListItemSelected(ItemList.ItemListSelectedEventArgs args)
    {
        if (args.ItemIndex < 0 || args.ItemIndex >= _visibleCannons.Count) // Sunrise edit - фильтр списка
            return;

        _radarControl.SelectedCannons.Add(_visibleCannons[args.ItemIndex].Entity); // Sunrise edit - фильтр списка
        UpdateStatus();
    }

    private void OnListItemDeselected(ItemList.ItemListDeselectedEventArgs args)
    {
        if (args.ItemIndex < 0 || args.ItemIndex >= _visibleCannons.Count) // Sunrise edit - фильтр списка
            return;

        _radarControl.SelectedCannons.Remove(_visibleCannons[args.ItemIndex].Entity); // Sunrise edit - фильтр списка
        UpdateStatus();
    }

    private void SyncListSelectionToRadarSelection()
    {
        for (var i = 0; i < _visibleCannons.Count; i++) // Sunrise edit - фильтр списка
            _cannonList[i].Selected = _radarControl.SelectedCannons.Contains(_visibleCannons[i].Entity); // Sunrise edit - фильтр списка
    }

    private void UpdateStatus()
    {
        if (_radarControl.SelectedCannons.Count == 0)
        {
            _statusLabel.Text = "No cannon selected";
            return;
        }

        var sb = new System.Text.StringBuilder();
        foreach (var cannon in _cannons)
        {
            if (!_radarControl.SelectedCannons.Contains(cannon.Entity))
                continue;

            if (sb.Length > 0) sb.Append('\n');
            sb.Append(cannon.CooldownSeconds > 0f
                ? $"{cannon.Name}: COOLDOWN {cannon.CooldownSeconds:F1}s"
                : cannon.Name);
        }
        _statusLabel.Text = sb.Length > 0 ? sb.ToString() : "No cannon selected";
    }
}
