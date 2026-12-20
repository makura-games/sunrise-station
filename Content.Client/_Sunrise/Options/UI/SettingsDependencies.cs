using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Options.UI;

/// <summary>
/// Доступность дочерних настроек без изменения их сохранённых значений.
/// Условия читаются из элементов интерфейса, включая ещё не применённые изменения.
/// </summary>
public sealed class SettingsDependencies
{
    private readonly List<Dependency> _dependencies = new();

    public void Add(Func<bool> enabled, params Control[] controls)
    {
        _dependencies.Add(new Dependency(enabled, controls));
    }

    public void Update()
    {
        foreach (var dependency in _dependencies)
        {
            var enabled = dependency.Enabled();
            if (dependency.Previous == enabled)
                continue;

            dependency.Previous = enabled;
            foreach (var control in dependency.Controls)
                SetEnabled(control, enabled);

            if (enabled)
            {
                foreach (var (target, original) in dependency.ToolTips)
                    target.ToolTip = original;
                dependency.ToolTips.Clear();
            }
            else
            {
                foreach (var control in dependency.Controls)
                    SetHint(control, dependency.ToolTips);
            }
        }
    }

    private static void SetHint(Control target, Dictionary<Control, string?> originals)
    {
        if (target.MouseFilter != Control.MouseFilterMode.Ignore)
        {
            originals[target] = target.ToolTip;
            target.ToolTip = Loc.GetString("sunrise-settings-dependency-hint");
        }

        foreach (var child in target.Children)
            SetHint(child, originals);
    }

    public static void SetEnabled(Control control, bool enabled)
    {
        control.Modulate = enabled ? Color.White : Color.FromHex("#FFFFFF80");
        SetInputEnabled(control, enabled);
    }

    private static void SetInputEnabled(Control control, bool enabled)
    {
        switch (control)
        {
            case BaseButton button:
                button.Disabled = !enabled;
                break;
            case Slider slider:
                slider.Disabled = !enabled;
                break;
            case LineEdit edit:
                edit.Editable = enabled;
                break;
        }

        foreach (var child in control.Children)
            SetInputEnabled(child, enabled);
    }

    private sealed class Dependency(Func<bool> enabled, Control[] controls)
    {
        public readonly Func<bool> Enabled = enabled;
        public readonly Control[] Controls = controls;
        public readonly Dictionary<Control, string?> ToolTips = new();
        public bool? Previous;
    }
}
