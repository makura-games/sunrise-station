using Content.Client.Items.UI;
using Content.Client.Message;
using Content.Client.Stylesheets;
using Content.Shared._Sunrise.Photography;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Photography;

/// <summary>
/// Отображает оставшееся количество кадров в статусе полароида в руке.
/// </summary>
public sealed class SunriseInstantCameraStatusControl : PollingItemStatusControl<SunriseInstantCameraStatusControl.Data>
{
    private readonly Entity<SunriseInstantCameraComponent> _parent;
    private readonly RichTextLabel _label;

    public SunriseInstantCameraStatusControl(Entity<SunriseInstantCameraComponent> parent)
    {
        _parent = parent;
        _label = new RichTextLabel { StyleClasses = { StyleClass.ItemStatus } };
        AddChild(_label);
    }

    protected override Data PollData()
    {
        return new Data(_parent.Comp.Remaining, SunriseInstantCameraComponent.Capacity);
    }

    protected override void Update(in Data data)
    {
        var markup = Loc.GetString("sunrise-camera-status-shots",
            ("current", data.Remaining),
            ("max", data.Max));
        _label.SetMarkup(markup);
    }

    public readonly record struct Data(int Remaining, int Max);
}
