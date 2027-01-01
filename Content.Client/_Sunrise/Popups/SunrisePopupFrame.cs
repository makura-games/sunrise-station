using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;

namespace Content.Client._Sunrise.Popups;

internal enum SunrisePopupTheme : byte
{
    Pixel,
    Minimal,
}

internal sealed class SunrisePopupFrame(IResourceCache resources)
{
    internal const float AnchorGap = 10;
    private static readonly Color MinimalBackground = Color.FromHex("#222127");
    private readonly Texture _frame = resources.GetResource<RSIResource>("/Textures/Interface/Misc/progress_bar.rsi").RSI["icon"].Frame0;

    internal void Draw(DrawingHandleScreen handle, UIBox2 bounds, float uiScale, float alpha, SunrisePopupTheme theme, float opacity)
    {
        if (theme == SunrisePopupTheme.Minimal)
        {
            handle.DrawRect(bounds, MinimalBackground.WithAlpha(alpha * opacity));
            return;
        }

        // У рамки пиксельной темы высотой 7 пикселей растягивается только центральная строка.
        const int edge = 3;
        var sourceX = new Vector4(0, edge, _frame.Width - edge, _frame.Width);
        var sourceY = new Vector4(0, edge, _frame.Height - edge, _frame.Height);

        // Толщина граней не должна меняться во время анимации появления.
        var inset = MathF.Min(MathF.Max(1, MathF.Round(edge * uiScale)),
            MathF.Floor(MathF.Min(bounds.Width, bounds.Height) * 0.5f));
        var xs = new Vector4(bounds.Left, bounds.Left + inset, bounds.Right - inset, bounds.Right);
        var ys = new Vector4(bounds.Top, bounds.Top + inset, bounds.Bottom - inset, bounds.Bottom);
        var border = Color.White.WithAlpha(alpha);
        var background = Color.White.WithAlpha(alpha * opacity);

        for (var y = 0; y < 3; y++)
        {
            for (var x = 0; x < 3; x++)
            {
                var target = new UIBox2(xs[x], ys[y], xs[x + 1], ys[y + 1]);
                var source = new UIBox2(sourceX[x], sourceY[y], sourceX[x + 1], sourceY[y + 1]);
                handle.DrawTextureRectRegion(_frame, target, source, x == 1 && y == 1 ? background : border);
            }
        }
    }
}
