using Content.Shared._Sunrise.Xenobiology.MiscItems;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._Sunrise.Xenobiology.UI;

[UsedImplicitly]
public sealed class SlimeScannerBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SlimeAnalyzerWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<SlimeAnalyzerWindow>();
        _window.Title = Loc.GetString("slime-analyzer-title");
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        if (message is SlimeScannerScannedUserMessage scanMessage)
            _window?.Populate(scanMessage.State);
    }
}
