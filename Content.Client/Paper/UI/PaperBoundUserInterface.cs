using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;
using Content.Shared.Paper;
using static Content.Shared.Paper.PaperComponent;
using Content.Shared._Sunrise.Paper;

namespace Content.Client.Paper.UI;

[UsedImplicitly]
public sealed partial class PaperBoundUserInterface : BoundUserInterface // Sunrise - edit добавлен partial
{
    [ViewVariables]
    private PaperWindow? _window;

    public PaperBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }
    // Sunrise edit - разблокируем кнопку Save при отклонении сохранения сервером
    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        if (message is PaperSaveRejectedMessage)
        {
            _window?.OnSaveRejected();
        }
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<PaperWindow>();
        // Sunrise-Edit - передаём сущность бумаги для отображения подписей
        _window.PaperEntity = Owner;
        _window.OnSaved += InputOnTextEntered;
        InitializeTemplateFieldSupport(); // Sunrise - add

        if (EntMan.TryGetComponent<PaperComponent>(Owner, out var paper))
        {
            _window.MaxInputLength = paper.ContentSize;
        }
        if (EntMan.TryGetComponent<PaperVisualsComponent>(Owner, out var visuals))
        {
            _window.InitVisuals(Owner, visuals);
        }
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        _window?.Populate((PaperBoundUserInterfaceState) state);
    }

    private void InputOnTextEntered(string text)
    {
        SendMessage(new PaperInputTextMessage(text));
    }

}
