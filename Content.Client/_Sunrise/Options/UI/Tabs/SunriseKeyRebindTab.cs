using System.Linq;
using Content.Client.Stylesheets;
using Content.Shared.Input;
using Content.Shared._Sunrise.Weapons.Ranged.Underbarrel;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Options.UI.Tabs;

/// <summary>
/// Независимый редактор форковых привязок; изменения ввода выполняются после обработки события клавиши.
/// </summary>
public sealed partial class SunriseKeyRebindTab : BoxContainer
{
    [Dependency] private IInputManager _input = default!;

    private readonly Dictionary<BoundKeyFunction, BindingRow> _rows = new();
    private readonly Queue<Action> _deferred = new();
    private PendingBinding? _pending;

    public SunriseKeyRebindTab()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        var rows = new BoxContainer { Orientation = LayoutOrientation.Vertical, Margin = new Thickness(8) };
        AddChild(new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, Children = { rows } });
        BoundKeyFunction[] functions =
        [
            ContentKeyFunctions.ToggleStanding, ContentKeyFunctions.CockGun, UnderbarrelKeyFunctions.ToggleBreech, ContentKeyFunctions.MeleeGunAttack,
            ContentKeyFunctions.Jump, ContentKeyFunctions.Reloading, ContentKeyFunctions.Interact,
            ContentKeyFunctions.LookUp, ContentKeyFunctions.OpenMentorHelp,
            ContentKeyFunctions.OpenHelpChoice, ContentKeyFunctions.OpenMessenger,
        ];
        foreach (var function in functions)
        {
            var first = CreateBindingButton(function, 0, StyleClass.ButtonOpenRight);
            var second = CreateBindingButton(function, 1, StyleClass.ButtonOpenLeft);
            var reset = new Button { Text = Loc.GetString("ui-options-bind-reset"), StyleClasses = { StyleClass.Negative } };
            reset.OnPressed += _ => DeferSave(() => _input.ResetBindingsFor(function));
            var title = new RichTextLabel
            {
                VerticalAlignment = VAlignment.Center,
                Text = Loc.GetString($"ui-options-function-{CaseConversion.PascalToKebab(function.FunctionName)}"),
            };
            rows.AddChild(new SettingsRow
            {
                Children = { title, new BoxContainer { Children = { first, second, reset } } },
            });
            _rows.Add(function, new BindingRow([first, second], reset));
        }

        var resetAll = new Button { Text = Loc.GetString("sunrise-settings-reset-bindings") };
        resetAll.OnPressed += _ => DeferSave(() =>
        {
            foreach (var function in _rows.Keys)
                _input.ResetBindingsFor(function);
        });
        rows.AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            Margin = new Thickness(8),
            Children =
            {
                new Label { Text = Loc.GetString("ui-options-binds-explanation"), StyleClasses = { StyleClass.LabelSubText } },
                resetAll,
            },
        });
        RefreshRows();
    }

    private Button CreateBindingButton(BoundKeyFunction function, int slot, string style)
    {
        var button = new Button { MinWidth = 80, HorizontalExpand = true, StyleClasses = { style } };
        button.OnPressed += _ =>
        {
            _pending = new PendingBinding(function, slot);
            RefreshRows();
        };
        button.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.UIRightClick)
                return;
            args.Handle();
            _pending = null;
            DeferSave(() =>
            {
                var bindings = _input.GetKeyBindings(function);
                if (slot < bindings.Count)
                    _input.RemoveBinding(bindings[slot]);
            });
        };
        return button;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _input.FirstChanceOnKeyEvent += OnKeyEvent;
        _input.OnKeyBindingAdded += OnBindingChanged;
        _input.OnKeyBindingRemoved += OnBindingChanged;
        _input.OnInputModeChanged += RefreshRows;
        RefreshRows();
    }

    protected override void ExitedTree()
    {
        _deferred.Clear();
        base.ExitedTree();
        _input.FirstChanceOnKeyEvent -= OnKeyEvent;
        _input.OnKeyBindingAdded -= OnBindingChanged;
        _input.OnKeyBindingRemoved -= OnBindingChanged;
        _input.OnInputModeChanged -= RefreshRows;
        _pending = null;
    }

    private void OnBindingChanged(IKeyBinding binding)
    {
        if (_rows.ContainsKey(binding.Function))
            RefreshRows();
    }

    private void RefreshRows()
    {
        foreach (var (function, row) in _rows)
        {
            var bindings = _input.GetKeyBindings(function);
            for (var slot = 0; slot < row.Buttons.Length; slot++)
            {
                var button = row.Buttons[slot];
                button.Text = _pending == new PendingBinding(function, slot)
                    ? Loc.GetString("ui-options-key-prompt")
                    : slot < bindings.Count ? bindings[slot].GetKeyString() : Loc.GetString("ui-options-unbound");
                button.Disabled = slot > bindings.Count;
            }
            row.Reset.Disabled = !_input.IsKeyFunctionModified(function);
        }
    }

    private void OnKeyEvent(KeyEventArgs args, KeyEventType type)
    {
        if (_pending is not { } pending || !VisibleInTree)
            return;
        args.Handle();
        if (type != KeyEventType.Up)
            return;

        _pending = null;
        if (args.Key == Keyboard.Key.Escape)
        {
            RefreshRows();
            return;
        }

        var modifiers = new List<Keyboard.Key>();
        if (args.Control && args.Key != Keyboard.Key.Control)
            modifiers.Add(Keyboard.Key.Control);
        if (args.Shift && args.Key != Keyboard.Key.Shift)
            modifiers.Add(Keyboard.Key.Shift);
        if (args.Alt && args.Key != Keyboard.Key.Alt)
            modifiers.Add(Keyboard.Key.Alt);
        if (args.System && args.Key is not (Keyboard.Key.LSystem or Keyboard.Key.RSystem) && modifiers.Count < 3)
            modifiers.Add(Keyboard.Key.LSystem);
        var keys = modifiers.Concat(Enumerable.Repeat(Keyboard.Key.Unknown, 3)).Take(3).ToArray();
        DeferSave(() =>
        {
            var bindings = _input.GetKeyBindings(pending.Function);
            var previous = pending.Slot < bindings.Count ? bindings[pending.Slot] : null;
            var registration = previous == null
                ? new KeyBindingRegistration { Function = pending.Function }
                : CopyBinding(previous);
            registration.BaseKey = args.Key;
            registration.Mod1 = keys[0];
            registration.Mod2 = keys[1];
            registration.Mod3 = keys[2];
            registration.CanFocus = args.Key is Keyboard.Key.MouseLeft or Keyboard.Key.MouseRight or Keyboard.Key.MouseMiddle;

            // Движок добавляет привязки в конец списка. Возвращаем следующие за выбранной в том же порядке.
            var following = bindings.Skip(pending.Slot + 1).Select(CopyBinding).ToArray();
            for (var index = bindings.Count - 1; index >= pending.Slot; index--)
                _input.RemoveBinding(bindings[index]);
            _input.RegisterBinding(registration);
            foreach (var binding in following)
                _input.RegisterBinding(binding);
        });
    }

    private static KeyBindingRegistration CopyBinding(IKeyBinding binding)
    {
        return new KeyBindingRegistration
        {
            Function = binding.Function,
            BaseKey = binding.BaseKey,
            Mod1 = binding.Mod1,
            Mod2 = binding.Mod2,
            Mod3 = binding.Mod3,
            Priority = binding.Priority,
            Type = binding.BindingType,
            CanFocus = binding.CanFocus,
            CanRepeat = binding.CanRepeat,
            AllowSubCombs = binding.AllowSubCombs,
            CommandWhenUIFocused = binding.CommandWhenUIFocused,
        };
    }

    private void DeferSave(Action action)
    {
        _deferred.Enqueue(() =>
        {
            action();
            _input.SaveToUserData();
            RefreshRows();
        });
    }

    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        if (!newVisible)
        {
            _pending = null;
            RefreshRows();
        }
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        while (_deferred.TryDequeue(out var action))
            action();
    }

    private readonly record struct PendingBinding(BoundKeyFunction Function, int Slot);
    private sealed record BindingRow(Button[] Buttons, Button Reset);
}
