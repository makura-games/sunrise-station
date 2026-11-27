using Content.Client.Eui;
using Content.Shared._Sunrise.ClockworkCult.UI;
using JetBrains.Annotations;
using Robust.Client.Graphics;

namespace Content.Client._Sunrise.ClockworkCult.UI;

/// <summary>
/// Клиентский EUI-обработчик окна подтверждения призыва Сердца Ратвара.
/// </summary>
[UsedImplicitly]
public sealed class ConfirmSummonHeartEui : BaseEui
{
    private readonly ConfirmSummonHeartWindow _window;
    private bool _choiceSent;

    public ConfirmSummonHeartEui()
    {
        _window = new ConfirmSummonHeartWindow();

        _window.ConfirmButton.OnPressed += _ =>
        {
            if (_choiceSent)
                return;

            _choiceSent = true;
            SendMessage(new ConfirmSummonHeartChoiceMessage(ConfirmSummonHeartUiButton.Confirm));
            _window.Close();
        };

        _window.CancelButton.OnPressed += _ =>
        {
            if (_choiceSent)
                return;

            _choiceSent = true;
            SendMessage(new ConfirmSummonHeartChoiceMessage(ConfirmSummonHeartUiButton.Cancel));
            _window.Close();
        };

        _window.OnClose += () =>
        {
            if (_choiceSent)
                return;

            _choiceSent = true;
            SendMessage(new ConfirmSummonHeartChoiceMessage(ConfirmSummonHeartUiButton.Cancel));
        };
    }

    public override void Opened()
    {
        IoCManager.Resolve<IClyde>().RequestWindowAttention();
        _window.OpenCentered();
    }

    public override void Closed()
    {
        _choiceSent = true;
        _window.Close();
    }
}
