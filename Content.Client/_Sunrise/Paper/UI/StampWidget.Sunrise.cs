using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

// ReSharper disable once CheckNamespace
namespace Content.Client.Paper.UI;

public sealed partial class StampWidget
{
    /// <summary>
    /// Адаптирует StampWidget для отображения подписей без рамки печати.
    /// </summary>
    
    /// <summary>
    /// Настраивает виджет для отображения подписи, убирая рамку печати и применяя курсивный шрифт с заданным цветом.
    /// </summary>
    /// <param name="text">Текст подписи.</param>
    /// <param name="color">Цвет текста и модуляции виджета.</param>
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
