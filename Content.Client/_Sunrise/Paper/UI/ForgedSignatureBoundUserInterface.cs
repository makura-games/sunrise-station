using Content.Shared._Sunrise.Paper;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._Sunrise.Paper.UI;

[UsedImplicitly]
public sealed class ForgedSignatureBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private ForgedSignatureWindow? _window;

    public ForgedSignatureBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<ForgedSignatureWindow>();
        _window.OnSignatureChanged += text => SendMessage(new ForgedSignatureChangedMessage(text));

        if (EntMan.TryGetComponent<ForgedSignatureComponent>(Owner, out var comp))
        {
            _window.SetCurrentSignature(comp.ForgedName, force: true);
        }
    }

    public void RefreshSignature(string signature)
    {
        _window?.SetCurrentSignature(signature);
    }
}
