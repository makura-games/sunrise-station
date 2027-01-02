using System.Numerics;
using System.Text;
using Content.Client.Popups;
using Content.Shared.Popups;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;

namespace Content.Client._Sunrise.Popups;

internal sealed class SunriseTextRenderer
{
    private readonly SunrisePopupFrame _frame;
    private readonly Font[] _pixel;
    private readonly Font[] _minimal;
    private readonly Font _minimalItalic;
    private static readonly Color Caution = Color.FromHex("#FF8580");
    private static readonly Color PixelActionColor = Color.FromHex("#D4D4DC");

    internal SunriseTextRenderer(IResourceCache resources)
    {
        _frame = new SunrisePopupFrame(resources);
        var pixel = resources.GetResource<FontResource>("/Fonts/Boxfont-round/Boxfont Round.ttf");
        var fallback = resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Regular.ttf");
        _minimalItalic = new VectorFont(resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Italic.ttf"), 10);
        _minimal = [new VectorFont(fallback, 10), new VectorFont(fallback, 12), new VectorFont(fallback, 14)];
        _pixel = [CreateFont(10), CreateFont(12), CreateFont(14)];

        Font CreateFont(int size) => new StackedFont(new VectorFont(pixel, size), new VectorFont(fallback, size));
    }

    internal static bool IsCaution(PopupType type) => type is PopupType.SmallCaution or PopupType.MediumCaution
        or PopupType.MediumCautionFloating or PopupType.LargeCaution;

    internal void DrawLabel(SunrisePopupSettings settings, SunrisePopupPlacement placement,
        DrawingHandleScreen handle, PopupSystem.PopupLabel label,
        Vector2 anchor, UIBox2 screen, float scale, float offset = 0f, float below = 0, bool action = false)
    {
        var alpha = action
            ? Math.Clamp((SunriseActionPopupSystem.ActionLifetime - label.TotalTime) / 0.25f, 0, 1)
            : Math.Clamp(2 * (1 - label.TotalTime / PopupSystem.GetPopupLifetime(label)), 0, 1);
        if (alpha <= 0 || string.IsNullOrWhiteSpace(label.Text))
            return;

        var progress = settings.Animations ? Math.Clamp(label.TotalTime / SunriseActionPopupSystem.AppearanceTime, 0f, 1f) : 1f;
        alpha *= progress;
        var minimal = settings.Theme == SunrisePopupTheme.Minimal;
        var fonts = minimal ? _minimal : _pixel;
        var italic = action && minimal;
        var font = italic ? _minimalItalic : label.Type switch
        {
            PopupType.Large or PopupType.LargeGreen or PopupType.LargeCaution => fonts[2],
            PopupType.Medium or PopupType.MediumCaution or PopupType.MediumCautionFloating => fonts[1],
            _ => fonts[0],
        };
        var color = IsCaution(label.Type) ? Caution : label.Type == PopupType.LargeGreen ? Color.LightGreen : Color.White;
        if (action && !minimal)
            color = PixelActionColor;

        var padding = MathF.Ceiling((minimal ? 3 : 5) * scale);
        var lineHeight = font.GetLineHeight(scale);
        var horizontalPadding = padding + (italic ? MathF.Ceiling(2 * scale) : 0);
        var maxWidth = MathF.Floor(MathF.Min(screen.Width - 2 * horizontalPadding, 320 * scale));
        if (maxWidth <= 0)
            return;

        var layout = label.TextLayout ??= new SunriseTextLayout();
        var width = layout.Measure(label.Text, font, scale, maxWidth) + 2 * horizontalPadding;
        var height = layout.Lines.Count * lineHeight + 2 * padding;
        var gap = (label is PopupSystem.CursorPopupLabel ? 16 : SunrisePopupFrame.AnchorGap) * scale;
        gap -= 6 * scale * (1 - progress);
        if (!placement.TryPlace(anchor, screen, new Vector2(width, height),
                gap, scale, out var bounds, below, horizontalOffset: offset))
            return;

        _frame.Draw(handle, bounds, scale, alpha, settings.Theme, settings.Opacity);
        var outline = TextOutline.Default with { Color = Color.Black.WithAlpha(alpha) };
        var y = bounds.Top + padding;
        foreach (var line in layout.Lines)
        {
            var x = MathF.Round(bounds.Left + (width - line.Width) / 2);
            handle.DrawString(font, new Vector2(x, y), label.Text.AsSpan(line.Start, line.Length),
                scale, color.WithAlpha(alpha), outline);
            y += lineHeight;
        }
    }
}
