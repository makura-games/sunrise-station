using System.Linq;
using Content.Client.Options.UI;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Options.UI;

/// <summary>
/// Адаптирует только экземпляры строк в окне Sunrise, сохраняя ванильные контролы без изменений.
/// </summary>
public sealed class SunriseSettingsLayout
{
    private readonly List<(OptionButton Button, Label Label)> _selectedLabels = new();

    public void Apply(Control root)
    {
        foreach (var child in root.Children.ToArray())
        {
            switch (child)
            {
                case OptionSlider slider:
                    var title = PrepareTitle(slider);
                    slider.Slider.ToolTip ??= slider.ToolTip;
                    slider.ValueLabel.ToolTip ??= slider.ToolTip;
                    title.Parent!.RemoveChild(title);
                    slider.Slider.Parent!.RemoveChild(slider.Slider);
                    slider.ValueLabel.Parent!.RemoveChild(slider.ValueLabel);
                    slider.RemoveAllChildren();
                    slider.AddChild(new SettingsRow
                    {
                        Children =
                        {
                            title,
                            new BoxContainer { Children = { slider.Slider, slider.ValueLabel } },
                        },
                    });
                    break;

                case OptionDropDown dropDown:
                    var name = PrepareTitle(dropDown);
                    name.Parent!.RemoveChild(name);
                    dropDown.Button.Parent!.RemoveChild(dropDown.Button);
                    dropDown.RemoveAllChildren();
                    dropDown.Button.HorizontalExpand = true;
                    if (FindLabel(dropDown.Button) is { } selected)
                    {
                        selected.ClipText = true;
                        selected.HorizontalExpand = true;
                        _selectedLabels.Add((dropDown.Button, selected));
                    }

                    dropDown.AddChild(new SettingsRow { Children = { name, dropDown.Button } });
                    break;

                default:
                    Apply(child);
                    break;
            }
        }
    }

    public void UpdateToolTips()
    {
        foreach (var (button, label) in _selectedLabels)
        {
            if (!button.Disabled)
                button.ToolTip = label.Text?.Trim();
        }
    }

    private static Label PrepareTitle(Control control)
    {
        var title = control.FindControl<Label>("NameLabel");
        title.MinWidth = 0;
        title.ClipText = true;
        title.MouseFilter = Control.MouseFilterMode.Pass;
        title.ToolTip = control.ToolTip ?? title.Text;
        title.VerticalAlignment = Control.VAlignment.Center;

        return title;
    }

    private static Label? FindLabel(Control control)
    {
        foreach (var child in control.Children)
        {
            if (child is Label label)
                return label;

            if (FindLabel(child) is { } nested)
                return nested;
        }

        return null;
    }
}
