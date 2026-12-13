using System.Linq;
using System.Numerics;
using Content.Client.Lobby;
using Content.Client.Station;
using Content.Client.Stylesheets;
using Content.Shared._Sunrise.DmArena;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.DmArena;

/// <summary>
/// Магазин арены: конструктор набора, готовые наборы и предпросмотр бойца.
/// </summary>
public sealed partial class DmArenaKitWindow : DefaultWindow
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IClientPreferencesManager _prefs = default!;

    public event Action<List<int>, bool>? OnSubmit;

    private readonly BoxContainer _shop = Vertical();
    private readonly BoxContainer _sets = Vertical();
    private readonly SpriteView _preview = new()
    {
        Scale = new Vector2(4, 4),
        SetSize = new Vector2(180, 180),
        OverrideDirection = Direction.South,
    };
    private readonly Label _players = new();
    private readonly Label _balance = new() { StyleClasses = { StyleClass.LabelHeading } };
    private readonly Button _save = MakeButton("dm-arena-preset-save");
    private readonly Button _load = MakeButton("dm-arena-preset-load");
    private readonly Button _last = MakeButton("dm-arena-preset-last");
    private readonly Dictionary<int, (Button Buy, Button Remove)> _rows = new();

    private DmArenaKitEuiState? _state;
    private List<int> _selection = new();
    private EntityUid? _dummy;

    public DmArenaKitWindow()
    {
        IoCManager.InjectDependencies(this);

        Title = Loc.GetString("dm-arena-kit-title");
        SetSize = new Vector2(760, 620);

        var tabs = new TabContainer { HorizontalExpand = true, VerticalExpand = true };
        AddTab(tabs, _shop, "dm-arena-tab-builder");
        AddTab(tabs, _sets, "dm-arena-tab-sets");

        var side = Vertical();
        side.MinWidth = 220;
        side.AddChild(_players);
        side.AddChild(_preview);
        side.AddChild(_balance);
        side.AddChild(_save);
        side.AddChild(_load);
        side.AddChild(_last);

        var clear = MakeButton("dm-arena-clear-items");
        clear.OnPressed += _ => Select(new List<int>());
        side.AddChild(clear);

        var confirm = MakeButton("dm-arena-to-battle");
        confirm.OnPressed += _ => OnSubmit?.Invoke(_selection.ToList(), false);
        side.AddChild(confirm);

        _save.OnPressed += _ => OnSubmit?.Invoke(_selection.ToList(), true);
        _load.OnPressed += _ => Select(_state!.Preset!.ToList());
        _last.OnPressed += _ => Select(_state!.Last!.ToList());

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
        };
        root.AddChild(tabs);
        root.AddChild(side);
        ContentsContainer.AddChild(root);

        OnClose += DeleteDummy;
    }

    public void SetState(DmArenaKitEuiState state)
    {
        _state = state;
        _players.Text = Loc.GetString("dm-arena-player-count", ("count", state.PlayerCount));

        _selection.RemoveAll(index => !state.Items.ContainsKey(index));
        DmArenaShop.RemoveOrphanAmmo(state.Items, _selection);

        BuildShop(state);
        BuildSets(state);
        Select(_selection);
    }

    private void BuildShop(DmArenaKitEuiState state)
    {
        _shop.RemoveAllChildren();
        _rows.Clear();

        var groups = state.Items.OrderBy(x => x.Key).GroupBy(x => (x.Value.Category, x.Value.Group));
        LocId? category = null;

        foreach (var group in groups)
        {
            if (group.Key.Category != category)
            {
                category = group.Key.Category;
                _shop.AddChild(new Label
                {
                    Text = Loc.GetString(group.Key.Category),
                    StyleClasses = { StyleClass.LabelHeading },
                });
            }

            if (group.Key.Group is { } name)
                _shop.AddChild(new Label { Text = Loc.GetString(name), StyleClasses = { StyleClass.LabelSubText } });

            foreach (var (index, item) in group)
            {
                _shop.AddChild(MakeRow(index, item));
            }
        }
    }

    private Control MakeRow(int index, DmArenaStoreItem item)
    {
        var icon = new EntityPrototypeView { SetSize = new Vector2(40, 40) };
        icon.SetPrototype(item.Sprite);

        var buy = new Button { HorizontalExpand = true, ToggleMode = true, ToolTip = Describe(item) };
        buy.OnPressed += _ => Toggle(index);

        var remove = new Button { Text = "−", MinWidth = 32 };
        remove.OnPressed += _ =>
        {
            var result = _selection.ToList();
            result.Remove(index);
            DmArenaShop.RemoveOrphanAmmo(_state!.Items, result);
            Select(result);
        };

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        row.AddChild(icon);
        row.AddChild(buy);

        if (item.MaxCount > 1)
            row.AddChild(remove);

        _rows[index] = (buy, remove);
        return row;
    }

    private string Describe(DmArenaStoreItem item)
    {
        var gear = _proto.Index(item.Gear);
        var contents = gear.Equipment.Values
            .Concat(gear.Inhand)
            .Concat(gear.Storage.Values.SelectMany(x => x))
            .GroupBy(id => id)
            .Select(x => x.Count() > 1 ? $"{ItemName(x.Key)} ×{x.Count()}" : ItemName(x.Key));

        return $"{_proto.Index(item.Sprite).Description}\n{string.Join(", ", contents)}";
    }

    private string ItemName(EntProtoId id)
    {
        return _proto.Index(id).Name;
    }

    private void Toggle(int index)
    {
        var item = _state!.Items[index];
        var count = _selection.Count(x => x == index);

        if (count >= item.MaxCount)
        {
            var result = _selection.Where(x => x != index).ToList();
            DmArenaShop.RemoveOrphanAmmo(_state.Items, result);
            Select(result);
            return;
        }

        Select(DmArenaShop.TryAdd(_state.Items, _selection, index, _state.Budget, _proto) ?? _selection);
    }

    private void Select(List<int> selection)
    {
        if (_state is not { } state)
            return;

        _selection = selection;

        foreach (var (index, row) in _rows)
        {
            var item = state.Items[index];
            var count = _selection.Count(x => x == index);
            var name = item.MaxCount > 1 && count > 0 ? $"{ItemName(item.Sprite)} ×{count}" : ItemName(item.Sprite);

            row.Buy.Text = Loc.GetString("dm-arena-shop-item", ("name", name), ("cost", item.Cost));
            row.Buy.Pressed = count > 0;
            row.Buy.Disabled = count == 0
                               && DmArenaShop.TryAdd(state.Items, _selection, index, state.Budget, _proto) == null;
            row.Remove.Disabled = count == 0;
        }

        _balance.Text = Loc.GetString(
            "dm-arena-balance",
            ("balance", state.Budget - _selection.Sum(index => state.Items[index].Cost)),
            ("budget", state.Budget));

        _save.Disabled = _selection.Count == 0;
        _load.Disabled = state.Preset == null;
        _last.Disabled = state.Last == null;

        UpdatePreview(state);
    }

    private void BuildSets(DmArenaKitEuiState state)
    {
        _sets.RemoveAllChildren();

        foreach (var set in state.Sets)
        {
            var indexes = set.Items
                .Select(gear => state.Items.First(x => x.Value.Gear == gear).Key)
                .ToList();
            var cost = indexes.Sum(index => state.Items[index].Cost);

            if (cost > state.Budget)
                continue;

            var button = new Button
            {
                Text = Loc.GetString("dm-arena-shop-item", ("name", Loc.GetString(set.Name)), ("cost", cost)),
                ToolTip = string.Join(", ", indexes.Select(index => ItemName(state.Items[index].Sprite))),
            };
            button.OnPressed += _ => Select(indexes.ToList());
            _sets.AddChild(button);
        }
    }

    private void UpdatePreview(DmArenaKitEuiState state)
    {
        DeleteDummy();

        var profile = _prefs.Preferences?.SelectedCharacter as HumanoidCharacterProfile;
        var dummy = UserInterfaceManager.GetUIController<LobbyUIController>().LoadProfileEntity(profile, null, false);
        var spawning = _entMan.System<StationSpawningSystem>();

        spawning.EquipStartingGear(dummy, state.BaseGear);

        foreach (var item in _selection.Select(index => state.Items[index]).OrderByDescending(item => item.EquipFirst))
        {
            spawning.EquipStartingGear(dummy, item.Gear);
        }

        _preview.SetEntity(dummy);
        _dummy = dummy;
    }

    private void DeleteDummy()
    {
        if (_dummy is { } dummy)
            _entMan.DeleteEntity(dummy);

        _dummy = null;
    }

    private static void AddTab(TabContainer tabs, Control content, LocId title)
    {
        var scroll = new ScrollContainer { HScrollEnabled = false };
        scroll.AddChild(content);
        tabs.AddChild(scroll);
        TabContainer.SetTabTitle(scroll, Loc.GetString(title));
    }

    private static BoxContainer Vertical()
    {
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 4,
        };
    }

    private static Button MakeButton(LocId text)
    {
        return new Button { Text = Loc.GetString(text) };
    }
}
