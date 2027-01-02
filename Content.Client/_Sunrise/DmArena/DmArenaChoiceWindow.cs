using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Sunrise.DmArena;

/// <summary>
/// Окно выбора из двух вариантов.
/// </summary>
public sealed class DmArenaChoiceWindow : DefaultWindow
{
    /// <summary>
    /// В onChoice приходит true для accept и false для decline; закрытие крестиком его не вызывает.
    /// </summary>
    public DmArenaChoiceWindow(LocId title, LocId text, LocId accept, LocId decline, Action<bool> onChoice)
    {
        Title = Loc.GetString(title);

        var buttons = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalAlignment = HAlignment.Center,
            SeparationOverride = 16,
        };
        buttons.AddChild(MakeButton(accept, true));
        buttons.AddChild(MakeButton(decline, false));

        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8 };
        box.AddChild(new Label { Text = Loc.GetString(text) });
        box.AddChild(buttons);
        ContentsContainer.AddChild(box);

        Button MakeButton(LocId label, bool choice)
        {
            var button = new Button { Text = Loc.GetString(label) };
            button.OnPressed += _ =>
            {
                onChoice(choice);
                Close();
            };
            return button;
        }
    }
}
