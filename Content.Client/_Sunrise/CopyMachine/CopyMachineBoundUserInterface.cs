using Content.Client.MassMedia.Ui;
using Content.Shared._Sunrise.CopyMachine;
using Robust.Client.UserInterface;

namespace Content.Client._Sunrise.CopyMachine;

public sealed class CopyMachineBoundUserInterface : BoundUserInterface
{
    private PhotoSelectorWindow? _selector;

    [ViewVariables]
    private CopyMachineMenu? _window;

    public CopyMachineBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey) { }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<CopyMachineMenu>();

        _window.OnPrintPressed += templateId =>
        {
            if (templateId != null)
                SendMessage(new CopyMachinePrintMessage(templateId));
        };

        _window.OnPhotoPressed += () => SendMessage(new CopyMachineRequestPhotosMessage());
        _window.OnCopyPressed += () =>
        {
            SendMessage(new CopyMachineCopyMessage());
        };

        _window.OnCancelQueueJobPressed += index =>
        {
            SendMessage(new CopyMachineCancelJobMessage(index));
        };
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is not CopyMachinePhotosMessage photos || _window == null)
            return;

        if (_selector == null)
        {
            _selector = new PhotoSelectorWindow { Title = Loc.GetString("copy-machine-menu-print-photo") };
            _selector.PhotoSelected += photo => SendMessage(new CopyMachinePrintPhotoMessage(photo));
            _selector.OnClose += () => _selector = null;
            _selector.Populate(photos.Photos);
            _selector.OpenCentered();
            return;
        }

        _selector.Populate(photos.Photos);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _selector?.Close();
        base.Dispose(disposing);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not CopyMachineBoundUserInterfaceState s || _window == null)
            return;

        _window.UpdateState(s);
    }
}
