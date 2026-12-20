using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._Sunrise.ClockworkCult.UI;

/// <summary>
/// Окно подтверждения призыва Сердца Ратвара при применении Странного осколка на Алтарь Верующих.
/// </summary>
public sealed class ConfirmSummonHeartWindow : DefaultWindow
{
    public readonly Button ConfirmButton;
    public readonly Button CancelButton;

    public ConfirmSummonHeartWindow()
    {
        Title = Loc.GetString("clockwork-altar-confirm-title");
        MinSize = new Vector2(440, 170);

        var body = new RichTextLabel
        {
            MinWidth = 400,
            MaxWidth = 420,
        };
        body.SetMessage(Loc.GetString("clockwork-altar-confirm-body"));

        ConfirmButton = new Button
        {
            Text = Loc.GetString("clockwork-altar-confirm-accept"),
        };

        CancelButton = new Button
        {
            Text = Loc.GetString("clockwork-altar-confirm-cancel"),
        };

        var buttons = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            Align = AlignMode.Center,
            Margin = new Thickness(0, 12, 0, 0),
        };
        buttons.AddChild(ConfirmButton);
        buttons.AddChild(new Control { MinSize = new Vector2(16, 0) });
        buttons.AddChild(CancelButton);

        var root = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            Margin = new Thickness(8, 8, 8, 8),
        };
        root.AddChild(body);
        root.AddChild(buttons);

        Contents.AddChild(root);
    }
}
