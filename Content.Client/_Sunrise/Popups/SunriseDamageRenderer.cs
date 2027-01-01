using System.Numerics;
using System.Text;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;

namespace Content.Client._Sunrise.Popups;

internal sealed class SunriseDamageRenderer
{
    private readonly SunrisePopupFrame _frame;
    private readonly Font _font;
    private readonly Font _minimalFont;
    private static readonly Color Separator = Color.FromHex("#36353B");

    internal SunriseDamageRenderer(IResourceCache resources)
    {
        _frame = new SunrisePopupFrame(resources);
        _font = new VectorFont(resources.GetResource<FontResource>("/Fonts/Boxfont-round/Boxfont Round.ttf"), 14);
        _minimalFont = new VectorFont(resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf"), 13);
    }

    private Font NumberFont(SunriseDamageSettings settings) =>
        settings.DamageTheme == SunrisePopupTheme.Minimal ? _minimalFont : _font;

    internal void Measure(SunriseFloatingPopupSystem.PopupGroup group, float uiScale, SunriseDamageSettings settings)
    {
        group.Layout.Measure(group.Rows, NumberFont(settings), uiScale, settings);
    }

    internal void DrawGroup(SunriseDamageSettings settings, SunrisePopupPlacement placement, DrawingHandleScreen handle,
        SunriseFloatingPopupSystem.PopupGroup group,
        Vector2 anchor,
        float uiScale,
        UIBox2 screen,
        float below = 0)
    {
        if (!group.IsVisible)
            return;

        var font = NumberFont(settings);
        var scale = uiScale * group.Scale;
        var alpha = group.Alpha;
        var layout = group.Layout;
        var width = MathF.Round(layout.Width * scale);
        var height = MathF.Round(layout.Height * scale);
        if (!placement.TryPlace(anchor, screen, new Vector2(width, height),
                (SunrisePopupFrame.AnchorGap + group.Offset) * uiScale, uiScale, out var bounds, below, numeric: true))
            return;
        _frame.Draw(handle, bounds, uiScale, alpha, settings.DamageTheme, settings.DamageOpacity);

        // Масштабируем содержимое целиком. Размер шрифтового атласа не зависит от фазы анимации.
        var previous = handle.GetTransform();
        handle.SetTransform(Matrix3x2.CreateScale(group.Scale) *
            Matrix3x2.CreateTranslation(bounds.TopLeft) * previous);
        try
        {
            DrawRows(handle, group, settings, font, uiScale);
        }
        finally
        {
            handle.SetTransform(previous);
        }
    }

    private static void DrawRows(DrawingHandleScreen handle, SunriseFloatingPopupSystem.PopupGroup group,
        SunriseDamageSettings settings, Font font, float uiScale)
    {
        var alpha = group.Alpha;
        var layout = group.Layout;
        var width = layout.Width * uiScale;
        var height = layout.Height * uiScale;
        var outline = TextOutline.Default with { Color = Color.Black.WithAlpha(alpha) };
        var visualCenterOffset = font.GetCharMetrics(new Rune('0'), uiScale) is { } metrics
            ? font.GetAscent(uiScale) - metrics.BearingY * 0.5f
            : font.GetHeight(uiScale) * 0.5f;
        var lineHeight = height / layout.Lines.Count;
        var margin = MathF.Max(1, MathF.Round(3 * uiScale));
        for (var i = 0; i < layout.Lines.Count; i++)
        {
            var line = layout.Lines[i];
            var top = i * lineHeight;
            if (i > 0)
            {
                var y = MathF.Round(top);
                handle.DrawRect(new UIBox2(margin, y, width - margin, y + 1),
                    Separator.WithAlpha(alpha * settings.DamageOpacity));
            }

            var x = (width - line.Width * uiScale) / 2;
            var centerY = top + lineHeight / 2;
            for (var j = line.Start; j < line.Start + line.Count; j++)
            {
                var row = group.Rows[j];
                var textX = x;
                if (settings.Icons && row.Icon is { } icon)
                {
                    var size = MathF.Round(SunrisePopupLayout.IconSize * uiScale);
                    var position = new Vector2(MathF.Round(x), MathF.Round(centerY - size / 2));
                    handle.DrawTextureRect(icon,
                        UIBox2.FromDimensions(position, new Vector2(size)),
                        Color.White.WithAlpha(alpha));

                    textX += (SunrisePopupLayout.IconSize + SunrisePopupLayout.IconGap) * uiScale;
                }

                var textPosition = new Vector2(MathF.Round(textX), MathF.Round(centerY - visualCenterOffset));
                var color = settings.Icons && row.Icon != null && settings.DamageTheme != SunrisePopupTheme.Minimal ? Color.White : row.Style.AccentColor;
                handle.DrawString(font, textPosition, row.Text, uiScale, color.WithAlpha(alpha), outline);
                x += (row.ContentWidth + SunrisePopupLayout.ItemGap) * uiScale;
            }
        }
    }
}
