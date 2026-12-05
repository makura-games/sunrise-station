using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

// ReSharper disable once CheckNamespace
namespace Content.Client.Paper.UI;

public sealed partial class StampWidget
{
    public void SetSignatureInfo(string text, Color color)
    {
        PanelOverride = null;

        StampedByLabel.Text = text;
        StampedByLabel.FontColorOverride = color;
        ModulateSelfOverride = color;

        var resCache = IoCManager.Resolve<IResourceCache>();
        if (resCache.TryGetResource<FontResource>("/Fonts/NotoSans/NotoSans-Italic.ttf", out var fontRes))
        {
            StampedByLabel.FontOverride = new VectorFont(fontRes, 18);
        }
    }
}
