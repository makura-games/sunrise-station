using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared._Sunrise.Administration;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Administration.UI.BanPanel;

/// <summary>
/// Кнопка с выпадающим списком флажков для выбора нескольких категорий нарушения.
/// </summary>
public sealed partial class BanViolationCategoryPicker : Button
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private const int MaxTextLength = 40;

    private readonly Popup _popup = new();

    // В порядке отметки: первой в бане идёт категория, которую админ отметил первой.
    private readonly List<string> _selected = [];
    private uint _frameLastPopupChanged;

    public event Action? OnSelectionChanged;

    public IReadOnlyList<string> Selected => _selected;

    public BanViolationCategoryPicker()
    {
        IoCManager.InjectDependencies(this);

        ToggleMode = true;
        OnToggled += OnButtonToggled;

        var list = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(10),
            SeparationOverride = 4,
        };

        foreach (var category in BanViolationCategories.GetSelectable(_prototypes))
        {
            var id = category.ID;
            var box = new CheckBox { Text = Loc.GetString(category.Name) };
            box.OnToggled += args => OnCategoryToggled(id, args.Pressed);
            list.AddChild(box);
        }

        var panel = new PanelContainer();
        panel.AddStyleClass(StyleClass.BorderedWindowPanel);
        panel.AddChild(list);

        _popup.AddChild(panel);
        _popup.OnVisibilityChanged += OnPopupVisibilityChanged;

        UpdateText();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        UserInterfaceManager.ModalRoot.AddChild(_popup);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _popup.Close();
        _popup.Orphan();
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        // Клик по кнопке сначала закрывает попап как клик снаружи, и без этой проверки сразу открыл бы его снова.
        if (_frameLastPopupChanged == _timing.CurFrame)
            return;

        base.KeyBindDown(args);
    }

    private void OnButtonToggled(ButtonToggledEventArgs args)
    {
        if (!args.Pressed)
        {
            _popup.Close();
            return;
        }

        _popup.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
        var size = Vector2.Max(_popup.DesiredSize, new Vector2(Width, 0));
        _popup.Open(UIBox2.FromDimensions(GlobalPosition + new Vector2(0, Height), size));
    }

    private void OnPopupVisibilityChanged(Control control)
    {
        Pressed = control.Visible;
        _frameLastPopupChanged = _timing.CurFrame;
    }

    private void OnCategoryToggled(string id, bool pressed)
    {
        _selected.Remove(id);
        if (pressed)
            _selected.Add(id);

        ModulateSelfOverride = null;
        UpdateText();
        OnSelectionChanged?.Invoke();
    }

    private void UpdateText()
    {
        if (_selected.Count == 0)
        {
            Text = Loc.GetString("ban-panel-violation-category-select");
            ToolTip = null;
            return;
        }

        var names = BanViolationCategories.GetNames(_prototypes, IoCManager.Resolve<ILocalizationManager>(), _selected);
        Text = names.Length <= MaxTextLength ? names : string.Concat(names.Substring(0, MaxTextLength - 1), "…");
        ToolTip = names;
    }
}
