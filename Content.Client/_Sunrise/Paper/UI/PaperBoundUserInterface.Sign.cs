// ReSharper disable once CheckNamespace
namespace Content.Client.Paper.UI;

public sealed partial class PaperBoundUserInterface
{
    public void RefreshSignatures()
    {
        _window?.RefreshSignaturesOnly();
    }
}
