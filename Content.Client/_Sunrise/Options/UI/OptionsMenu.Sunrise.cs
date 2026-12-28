using Robust.Client.Graphics;
using Content.Client._Sunrise.Options.UI;
using Content.Client._Sunrise.Options.UI.Tabs;
using Content.Client.Stylesheets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client.Options.UI;

public sealed partial class OptionsMenu
{
    private readonly SettingsSidebar _sidebar = new();
    private readonly ExtraTab _sunrise = new() { VerticalExpand = true, HorizontalExpand = true };
    private readonly Button _gameButton = new() { Name = "GameScope", ToggleMode = true, HorizontalExpand = true };
    private readonly Button _sunriseButton = new() { Name = "SunriseScope", ToggleMode = true, HorizontalExpand = true };
    private readonly LineEdit _search = new() { Name = "SettingsSearch", HorizontalExpand = true };
    private readonly Button _clear = new() { Text = "×", MinWidth = 28 };
    private readonly Label _empty = new() { ClipText = true };
    private readonly List<(int Section, Control Target)> _matches = new();
    private int _current = -1;
    private Control? _destination;
    private bool _showSunrise;

    private TabContainer ActiveTabs => _showSunrise ? _sunrise.SectionTabs : Tabs;
    private SettingsSidebar ActiveSidebar => _showSunrise ? _sunrise.Sidebar : _sidebar;

    private void InitializeNavigation()
    {
        _sunrise.GraphicsPresetApplying += GraphicsTab.Control.RememberUnedited;
        _sunrise.GraphicsPresetApplied += GraphicsTab.Control.ReloadUnedited;
        SetSize = new(1040, 620);
        Tabs.Orphan();
        Tabs.HorizontalExpand = true;
        Tabs.VerticalExpand = true;
        _sidebar.Bind(Tabs);
        _sunrise.Sidebar.Orphan();
        _gameButton.Text = Loc.GetString("sunrise-settings-game-short");
        _sunriseButton.Text = "Sunrise";
        _gameButton.AddStyleClass(StyleClass.ButtonOpenRight);
        _sunriseButton.AddStyleClass(StyleClass.ButtonOpenLeft);
        _search.PlaceHolder = Loc.GetString("sunrise-settings-search");
        _empty.Text = Loc.GetString("sunrise-settings-empty");
        _clear.ToolTip = Loc.GetString("sunrise-settings-clear");

        var navigation = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            MinWidth = 204,
            MaxWidth = 204,
            SeparationOverride = 6,
            Children =
            {
                new BoxContainer { SeparationOverride = 0, Children = { _gameButton, _sunriseButton } },
                new BoxContainer { Children = { _search, _clear } },
                _empty,
                _sidebar,
                _sunrise.Sidebar,
            },
        };
        Contents.AddChild(new BoxContainer { SeparationOverride = 8, Children = { navigation, Tabs, _sunrise } });
        Contents.AddChild(new SearchHighlights(this) { MouseFilter = MouseFilterMode.Ignore });
        _gameButton.OnPressed += _ => ShowPage(false);
        _sunriseButton.OnPressed += _ => ShowPage(true);
        _clear.OnPressed += _ => ShowPage(_showSunrise);
        _search.OnTextChanged += args => Search(args.Text.Trim());
        _search.OnTextEntered += _ => NextMatch();
        Tabs.OnTabChanged += OnSectionChanged;
        _sunrise.SectionTabs.OnTabChanged += OnSectionChanged;
        ShowPage(false);
    }

    private void RefreshNavigation(bool admin)
    {
        _sidebar.SetSectionVisible(5, admin);
        if (!admin && Tabs.CurrentTab == 5)
            Tabs.CurrentTab = 0;

        _sunrise.ReloadValues();
        ShowPage(_showSunrise);
    }

    internal void SelectCommandTab(int tab)
    {
        // Команда options сохраняет прежнюю нумерацию с «Экстра» на нулевой позиции.
        if (tab == 0)
        {
            ShowPage(true);
            return;
        }

        var index = tab - 1;
        if ((uint) index >= Tabs.ChildCount || !Tabs.GetTabVisible(index))
            return;

        ShowPage(false);
        Tabs.CurrentTab = index;
    }

    private void ShowPage(bool sunrise)
    {
        ResetSearch();
        _showSunrise = sunrise;
        _search.SetText(string.Empty);
        _gameButton.Pressed = _sidebar.Visible = Tabs.Visible = !sunrise;
        _sunriseButton.Pressed = _sunrise.Sidebar.Visible = _sunrise.Visible = sunrise;
    }

    private void ResetSearch()
    {
        _destination = null;
        _matches.Clear();
        _current = -1;
        ActiveSidebar.ShowMatches(null);
        _clear.Visible = _empty.Visible = false;
    }

    private void Search(string query)
    {
        ResetSearch();
        if (query.Length == 0)
            return;

        _clear.Visible = true;
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tabs = ActiveTabs;
        for (var i = 0; i < tabs.ChildCount; i++)
        {
            if (!tabs.GetTabVisible(i))
                continue;

            var tab = tabs.GetChild(i);
            var section = TabContainer.GetTabTitle(tab) ?? string.Empty;
            var sectionMatch = Matches(section);
            var before = _matches.Count;
            foreach (var (control, title) in GetTitles(tab))
            {
                if (Matches(title) || words.Length > 1 && !sectionMatch && Matches($"{section} {title}"))
                    _matches.Add((i, control));
            }

            if (sectionMatch && before == _matches.Count)
                _matches.Add((i, tab));
        }

        var sections = new HashSet<int>();
        foreach (var match in _matches)
            sections.Add(match.Section);
        ActiveSidebar.ShowMatches(sections);
        _empty.Visible = _matches.Count == 0;
        OnSectionChanged(tabs.CurrentTab);
        if (_current < 0)
            NextMatch();

        bool Matches(string value)
        {
            foreach (var word in words)
            {
                if (!value.Contains(word, StringComparison.CurrentCultureIgnoreCase))
                    return false;
            }
            return true;
        }
    }

    private void NextMatch()
    {
        if (_matches.Count == 0)
            return;

        var next = (_current + 1) % _matches.Count;
        ActiveTabs.CurrentTab = _matches[next].Section;
        _current = next;
        _destination = _matches[next].Target;
    }

    private void OnSectionChanged(int index)
    {
        _current = _matches.FindIndex(match => match.Section == index);
        _destination = _current < 0 ? null : _matches[_current].Target;
    }

    private sealed class SearchHighlights(OptionsMenu menu) : Control
    {
        protected override void Draw(DrawingHandleScreen handle)
        {
            for (var i = 0; i < menu._matches.Count; i++)
            {
                var (section, target) = menu._matches[i];
                if (section != menu.ActiveTabs.CurrentTab || !target.VisibleInTree ||
                    target == menu.ActiveTabs.GetChild(section))
                    continue;

                // Ограничиваем подсветку видимой частью строки внутри прокрутки.
                var bounds = target.GlobalPixelRect;
                for (var parent = target.Parent; parent != null; parent = parent.Parent)
                {
                    if (parent.RectClipContent || parent is ScrollContainer)
                        bounds = bounds.Intersection(parent.GlobalPixelRect) ?? default;
                }
                if (bounds.Width <= 0 || bounds.Height <= 0)
                    continue;

                var rect = UIBox2.FromDimensions(bounds.TopLeft - GlobalPixelPosition, bounds.Size);
                var color = Color.Gold;
                handle.DrawRect(rect, color.WithAlpha(i == menu._current ? 0.26f : 0.15f));
                handle.DrawRect(rect, color.WithAlpha(i == menu._current ? 1f : 0.6f), false);
            }
        }
    }

    private static IEnumerable<(Control, string)> GetTitles(Control root)
    {
        foreach (var child in root.Children)
        {
            if (!child.Visible || child is BoxContainer && child.Name?.EndsWith("Slot") == true)
                continue;

            var text = child switch
            {
                CheckBox check => check.Text,
                OptionDropDown dropDown => dropDown.Title,
                OptionSlider slider => slider.Title,
                RichTextLabel rich => rich.Text,
                Label label => label.Text,
                _ => null,
            };
            if (!string.IsNullOrWhiteSpace(text))
            {
                yield return (child, text);
                continue;
            }

            if (child is BaseButton or OptionsTabControlRow)
                continue;

            foreach (var entry in GetTitles(child))
                yield return entry;
        }
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        // Позиция строки известна после пересчёта разметки выбранной вкладки.
        if (_destination is not { } target || target.Height <= 0)
            return;

        _destination = null;
        for (var parent = target.Parent; parent != null; parent = parent.Parent)
        {
            if (parent is not ScrollContainer scroll)
                continue;

            scroll.VScroll = Math.Max(0, scroll.VScroll + target.GlobalPosition.Y - scroll.GlobalPosition.Y - 12);
            break;
        }
    }
}
