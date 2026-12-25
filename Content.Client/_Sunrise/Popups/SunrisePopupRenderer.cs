using System.Numerics;
using System.Text;
using Content.Client.Popups;
using Content.Shared.Popups;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;

namespace Content.Client._Sunrise.Popups;

// Общая отрисовка для игрового мира и главного меню, где системы сущностей ещё не запущены.
internal abstract class SunrisePopupRenderer
{
    internal abstract SunrisePopupSettings Settings { get; }
    internal readonly SunrisePopupPlacement Placement = new();
    private readonly Font _font;
    private readonly Font _minimalFont;
    private Font NumberFont => Settings.DamageTheme == SunrisePopupTheme.Minimal ? _minimalFont : _font;
    private readonly Font[] _pixel;
    private readonly Font[] _minimal;
    private readonly Font _minimalItalic;
    private readonly List<Line> _lines = new();
    private static readonly Color Caution = Color.FromHex("#FF8580");
    private static readonly Color PixelActionColor = Color.FromHex("#D4D4DC");
    private readonly record struct Line(int Start, int Length, float Width);

    internal const float AnchorGap = 10;
    private static readonly Color Separator = Color.FromHex("#36353B");

    private readonly Texture _frame;
    private static readonly Color MinimalBackground = Color.FromHex("#222127");

    protected SunrisePopupRenderer(IResourceCache resources)
    {
        _frame = resources.GetResource<RSIResource>("/Textures/Interface/Misc/progress_bar.rsi").RSI["icon"].Frame0;
        _font = new VectorFont(resources.GetResource<FontResource>("/Fonts/Boxfont-round/Boxfont Round.ttf"), 14);
        _minimalFont = new VectorFont(resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf"), 13);
        var pixel = resources.GetResource<FontResource>("/Fonts/Boxfont-round/Boxfont Round.ttf");
        var fallback = resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Regular.ttf");
        _minimalItalic = new VectorFont(resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Italic.ttf"), 10);
        _minimal = [new VectorFont(fallback, 10), new VectorFont(fallback, 12), new VectorFont(fallback, 14)];
        _pixel = [CreateFont(10), CreateFont(12), CreateFont(14)];

        Font CreateFont(int size) => new StackedFont(new VectorFont(pixel, size), new VectorFont(fallback, size));
    }

    protected static bool IsCaution(PopupType type) => type is PopupType.SmallCaution or PopupType.MediumCaution
        or PopupType.MediumCautionFloating or PopupType.LargeCaution;

    internal void Measure(SunriseFloatingPopupSystem.PopupGroup group, float uiScale)
    {
        group.Layout.Measure(group.Rows, NumberFont, uiScale, Settings);
    }

    private void DrawFrame(DrawingHandleScreen handle, UIBox2 bounds, float uiScale, float alpha, SunrisePopupTheme theme, float opacity)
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
    internal void DrawGroup(DrawingHandleScreen handle,
        SunriseFloatingPopupSystem.PopupGroup group,
        Vector2 anchor,
        float uiScale,
        UIBox2 screen,
        float below = 0)
    {
        if (!group.IsVisible)
            return;

        var scale = uiScale * group.Scale;
        var alpha = group.Alpha;
        var zeroMetrics = NumberFont.GetCharMetrics(new Rune('0'), uiScale);
        var ascent = NumberFont.GetAscent(uiScale);
        var visualCenterOffset = zeroMetrics is { } metrics
            ? (ascent - metrics.BearingY * 0.5f) * group.Scale
            : NumberFont.GetHeight(uiScale) * group.Scale * 0.5f;

        var layout = group.Layout;
        var width = MathF.Round(layout.Width * scale);
        var height = MathF.Round(layout.Height * scale);
        if (!Placement.TryPlace(anchor, screen, new Vector2(width, height),
                (AnchorGap + group.Offset) * uiScale, uiScale, out var bounds, below, numeric: true))
            return;
        DrawFrame(handle, bounds, uiScale, alpha, Settings.DamageTheme, Settings.DamageOpacity);

        var lineHeight = height / layout.Lines.Count;
        var margin = MathF.Max(1, MathF.Round(3 * uiScale));
        for (var i = 0; i < layout.Lines.Count; i++)
        {
            var line = layout.Lines[i];
            var top = bounds.Top + i * lineHeight;
            if (i > 0)
            {
                var y = MathF.Round(top);
                handle.DrawRect(new UIBox2(bounds.Left + margin, y, bounds.Right - margin, y + 1),
                    Separator.WithAlpha(alpha * Settings.DamageOpacity));
            }

            var x = bounds.Left + (width - line.Width * scale) / 2;
            var centerY = top + lineHeight / 2;
            for (var j = line.Start; j < line.Start + line.Count; j++)
            {
                var row = group.Rows[j];
                var textX = x;
                if (Settings.Icons && row.Icon is { } icon)
                {
                    var size = MathF.Round(SunrisePopupLayout.IconSize * scale);
                    var position = new Vector2(MathF.Round(x), MathF.Round(centerY - size / 2));
                    handle.DrawTextureRect(icon,
                        UIBox2.FromDimensions(position, new Vector2(size)),
                        Color.White.WithAlpha(alpha));

                    textX += (SunrisePopupLayout.IconSize + SunrisePopupLayout.IconGap) * scale;
                }

                var textPosition = new Vector2(MathF.Round(textX), MathF.Round(centerY - visualCenterOffset));
                var color = Settings.Icons && Settings.DamageTheme != SunrisePopupTheme.Minimal ? Color.White : row.Style.AccentColor;
                DrawValue(handle, row.Text, textPosition, uiScale, group.Scale, color.WithAlpha(alpha));
                x += (row.ContentWidth + SunrisePopupLayout.ItemGap) * scale;
            }
        }
    }

    private void DrawValue(DrawingHandleScreen handle, string text, Vector2 position, float uiScale, float scale, Color color)
    {
        // Масштаб шрифта — ключ атласа глифов. Анимацию выполняем матрицей, не создавая атлас на каждый кадр.
        var previous = handle.GetTransform();
        handle.SetTransform(Matrix3x2.CreateScale(scale, position) * previous);
        try
        {
            handle.DrawString(NumberFont,
                position,
                text,
                uiScale,
                color,
                TextOutline.Default with { Color = Color.Black.WithAlpha(color.A) });
        }
        finally
        {
            handle.SetTransform(previous);
        }
    }

    internal void DrawLabel(DrawingHandleScreen handle, PopupSystem.PopupLabel label,
        Vector2 anchor, UIBox2 screen, float scale, float offset = 0f, float below = 0, bool action = false)
    {
        var alpha = action
            ? Math.Clamp((SunriseFloatingPopupSystem.ActionLifetime - label.TotalTime) / 0.25f, 0, 1)
            : Math.Clamp(2 * (1 - label.TotalTime / PopupSystem.GetPopupLifetime(label)), 0, 1);
        if (alpha <= 0 || string.IsNullOrWhiteSpace(label.Text))
            return;

        var progress = Settings.Animations ? Math.Clamp(label.TotalTime / SunriseFloatingPopupSystem.AppearanceTime, 0f, 1f) : 1f;
        alpha *= progress;
        var minimal = Settings.Theme == SunrisePopupTheme.Minimal;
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

        var width = Wrap(label.Text, font, scale, maxWidth) + 2 * horizontalPadding;
        var height = _lines.Count * lineHeight + 2 * padding;
        var gap = (label is PopupSystem.CursorPopupLabel ? 16 : AnchorGap) * scale;
        gap -= 6 * scale * (1 - progress);
        if (!Placement.TryPlace(anchor, screen, new Vector2(width, height),
                gap, scale, out var bounds, below, horizontalOffset: offset))
            return;

        DrawFrame(handle, bounds, scale, alpha, Settings.Theme, Settings.Opacity);
        var outline = TextOutline.Default with { Color = Color.Black.WithAlpha(alpha) };
        var y = bounds.Top + padding;
        foreach (var line in _lines)
        {
            var x = MathF.Round(bounds.Left + (width - line.Width) / 2);
            handle.DrawString(font, new Vector2(x, y), label.Text.AsSpan(line.Start, line.Length),
                scale, color.WithAlpha(alpha), outline);
            y += lineHeight;
        }
    }

    // Сохраняем диапазоны исходной строки без выделения подстрок на каждом кадре.
    private float Wrap(string text, Font font, float scale, float maxWidth)
    {
        _lines.Clear();
        var widest = 0f;
        var start = 0;
        var width = 0f;
        var space = -1;
        var beforeSpace = 0f;
        var afterSpace = 0f;
        var index = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var next = index + rune.Utf16SequenceLength;
            if (rune.Value == '\n')
            {
                AddLine(index, width);
                start = next;
                width = 0;
            }
            else
            {
                var advance = font.GetCharMetrics(rune, scale)?.Advance ?? 0;
                if (Rune.IsWhiteSpace(rune))
                {
                    space = index;
                    beforeSpace = width;
                    afterSpace = width + advance;
                }

                if (width + advance > maxWidth && index > start)
                {
                    if (space > start)
                    {
                        var resume = space == index ? next : space + 1;
                        AddLine(space, beforeSpace);
                        start = resume;
                        width -= afterSpace;
                    }
                    if (index > start && width + advance > maxWidth)
                    {
                        AddLine(index, width);
                        start = index;
                        width = 0;
                    }
                }
                width += advance;
            }
            index = next;
        }
        if (start < text.Length || text.EndsWith('\n'))
            AddLine(text.Length, width);
        return widest;

        void AddLine(int end, float length)
        {
            _lines.Add(new Line(start, end - start, length));
            widest = MathF.Max(widest, length);
            space = -1;
        }
    }
}
