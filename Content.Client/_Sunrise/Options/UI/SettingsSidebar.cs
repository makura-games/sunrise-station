using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Options.UI;

/// <summary>
/// Боковая навигация с сохранением стандартного жизненного цикла вкладок.
/// </summary>
public sealed class SettingsSidebar : BoxContainer
{
    private readonly List<ContainerButton> _headers = new();
    private readonly List<Label> _labels = new();
    private readonly StyleBox _emptyTab = new StyleBoxFlat(Color.Transparent);
    private readonly HashSet<int> _hidden = new();
    private TabContainer? _tabs;
    private bool _searching;

    public SettingsSidebar()
    {
        Orientation = LayoutOrientation.Vertical;
        MinWidth = 180;
        SeparationOverride = 0;
    }

    public void Bind(TabContainer tabs, params string[] titles)
    {
        if (_tabs != null)
            _tabs.OnTabChanged -= OnTabChanged;

        _tabs = tabs;
        RemoveAllChildren();
        _headers.Clear();
        _hidden.Clear();
        _labels.Clear();
        tabs.TabsVisible = false;
        var count = titles.Length == 0 ? tabs.ChildCount : titles.Length;
        for (var i = 0; i < count; i++)
        {
            var index = i;
            var title = titles.Length == 0 ? TabContainer.GetTabTitle(tabs.GetChild(i)) ?? string.Empty : Loc.GetString(titles[i]);
            var button = new ContainerButton { ToggleMode = true, MinHeight = 30, StyleBoxOverride = _emptyTab };
            var label = new Label { Text = title, Margin = new Thickness(6, 4), MouseFilter = MouseFilterMode.Ignore };
            button.AddChild(label);
            button.OnPressed += _ =>
            {
                if (tabs.CurrentTab == index)
                    button.Pressed = true;
                else
                    tabs.CurrentTab = index;
            };
            AddChild(button);
            _headers.Add(button);
            _labels.Add(label);
            tabs.SetTabTitle(i, title);
        }

        tabs.OnTabChanged += OnTabChanged;
        OnTabChanged(tabs.CurrentTab);
    }

    public void SetSectionVisible(int index, bool visible)
    {
        if (visible)
            _hidden.Remove(index);
        else
            _hidden.Add(index);
        _headers[index].Visible = visible;
    }

    public void ShowMatches(HashSet<int>? matches)
    {
        _searching = matches != null;
        for (var i = 0; i < _headers.Count; i++)
            _headers[i].Visible = !_hidden.Contains(i) && (matches == null || matches.Contains(i));
        ApplyTabAppearance();
    }

    private void OnTabChanged(int index)
    {
        for (var i = 0; i < _headers.Count; i++)
            _headers[i].Pressed = i == index;
        ApplyTabAppearance();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        ApplyTabAppearance();
    }

    private void ApplyTabAppearance()
    {
        if (_tabs == null)
            return;

        _tabs.TryGetStyleProperty<StyleBox>(TabContainer.StylePropertyTabStyleBox, out var activeBox);
        _tabs.TryGetStyleProperty<StyleBox>(TabContainer.StylePropertyTabStyleBoxInactive, out var inactiveBox);
        var activeColor = _tabs.TabFontColorOverride ??
            (_tabs.TryGetStyleProperty<Color>(TabContainer.stylePropertyTabFontColor, out var selected) ? selected : Color.White);
        var inactiveColor = _tabs.TabFontColorInactiveOverride ??
            (_tabs.TryGetStyleProperty<Color>(TabContainer.StylePropertyTabFontColorInactive, out var inactive) ? inactive : Color.Gray);

        for (var i = 0; i < _headers.Count; i++)
        {
            var active = i == _tabs.CurrentTab;
            var box = (active ? activeBox : inactiveBox) ?? _emptyTab;
            if (!ReferenceEquals(_headers[i].StyleBoxOverride, box))
            {
                _headers[i].StyleBoxOverride = box;
                _headers[i].InvalidateMeasure();
            }
            _labels[i].FontColorOverride = active || _searching ? activeColor : inactiveColor;
        }
    }
}
