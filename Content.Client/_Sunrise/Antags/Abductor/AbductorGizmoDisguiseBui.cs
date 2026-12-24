using System.Numerics;
using Content.Client._Sunrise.UserInterface.Radial;
using Content.Shared._Sunrise.Antags.Abductor;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Antags.Abductor;

[UsedImplicitly]
public sealed class AbductorGizmoDisguiseBui(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private RadialContainer? _menu;

    protected override void Open()
    {
        base.Open();
        UpdateState(State);
    }

    protected override void UpdateState(BoundUserInterfaceState? state)
    {
        if (!IsOpened || state is not AbductorGizmoDisguisesState disguises)
            return;

        if (_menu != null)
        {
            _menu.Closed = null;
            _menu.Close();
            _menu = null;
        }

        if (disguises.Appearances.Count == 0)
        {
            Close();
            return;
        }

        _menu = new RadialContainer();
        _menu.Closed += Close;
        foreach (var appearance in disguises.Appearances)
        {
            var button = _menu.AddButton(FormattedMessage.EscapeText(appearance.Name), (string?) null);
            if (disguises.Selected == appearance.Entity)
                button.Controller.Modulate = Color.LightGreen;

            var view = new SpriteView
            {
                SetSize = new Vector2(42, 42),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                Stretch = SpriteView.StretchMode.Fill,
                MouseFilter = Control.MouseFilterMode.Ignore,
            };
            view.SetEntity(appearance.Entity);
            button.Controller.AddChild(view);
            button.Controller.OnPressed += _ => SelectAppearance(appearance.Entity);
        }

        _menu.OpenCentered();
    }

    private void SelectAppearance(NetEntity appearance)
    {
        SendMessage(new AbductorSelectAppearanceMessage(appearance));
        Close();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing || _menu == null)
            return;

        _menu.Closed = null;
        _menu.Close();
        _menu = null;
    }
}
