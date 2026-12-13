using System.Numerics;
using System.Text;
using Content.Client.Popups;
using Content.Shared.Popups;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Popups;

/// <summary>
/// Раскладывает существующие сообщения PopupSystem в пределах одного окна или прохода камеры.
/// Сроки жизни, повторы и предсказание остаются в PopupSystem.
/// </summary>
internal sealed class SunrisePopupPresenter
{
    private readonly SunriseFloatingPopupOverlay _overlay;
    private readonly PopupSystem _popups;
    private SunrisePopupSettings Settings => _overlay.Settings;
    private readonly Font[] _pixel;
    private readonly Font[] _minimal;
    private readonly Font _minimalItalic;
    internal float Duration => Settings.Duration;
    private readonly List<Line> _lines = new();
    private readonly List<WorldLabel> _visible = new();
    internal readonly SunrisePopupPlacement Placement = new();
    private readonly record struct WorldLabel(PopupSystem.WorldPopupLabel Label, Vector2 Anchor,
        float Below, int Priority, int Order, bool Action);
    private static readonly Color Caution = Color.FromHex("#FF8580");
    private readonly record struct Line(int Start, int Length, float Width);

    public bool HasWorldText => _popups.WorldLabels.Count != 0 || _overlay.Actions.Count != 0;

    public SunrisePopupPresenter(SunriseFloatingPopupOverlay overlay, PopupSystem popups,
        IResourceCache resources)
    {
        _overlay = overlay;
        _popups = popups;
        var pixel = resources.GetResource<FontResource>("/Fonts/Boxfont-round/Boxfont Round.ttf");
        var fallback = resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Regular.ttf");
        _minimalItalic = new VectorFont(resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Italic.ttf"), 10);
        _minimal = [new VectorFont(fallback, 10), new VectorFont(fallback, 12), new VectorFont(fallback, 14)];
        _pixel = [CreateFont(10), CreateFont(12), CreateFont(14)];

        Font CreateFont(int size) => new StackedFont(new VectorFont(pixel, size), new VectorFont(fallback, size));
    }

    public void Clear()
    {
        _visible.Clear();
        Placement.Clear();
        Placement.AvoidOverlap = Settings.AvoidOverlap;
    }

    public void DrawWorld(in OverlayDrawArgs args, Matrix3x2 matrix, float scale)
    {
        if (!HasWorldText)
            return;

        var viewer = _overlay.GetTextViewer(args);
        var viewerX = Vector2.Transform(viewer.Position, matrix).X;
        foreach (var label in _popups.WorldLabels)
            Collect(label, false, args, viewer, matrix);
        foreach (var action in _overlay.Actions)
            Collect(action, true, args, viewer, matrix);

        _visible.Sort(static (a, b) =>
        {
            var priority = a.Priority.CompareTo(b.Priority);
            if (priority != 0)
                return priority;
            var age = a.Label.TotalTime.CompareTo(b.Label.TotalTime);
            return age != 0 ? age : b.Order.CompareTo(a.Order);
        });
        foreach (var item in _visible)
        {
            var label = item.Label;
            var offset = 0f;
            if (Settings.Animations && label.Type is PopupType.SmallFloating or PopupType.MediumCautionFloating)
                offset = (item.Anchor.X >= viewerX ? 1 : -1) * MathF.Min(8, 12 * label.TotalTime);

            DrawLabel(args.ScreenHandle, label, item.Anchor, args.ViewportBounds, scale, offset, item.Below, item.Action);
        }
    }

    private void Collect(PopupSystem.WorldPopupLabel label, bool action, in OverlayDrawArgs args,
        Robust.Shared.Map.MapCoordinates viewer, Matrix3x2 matrix)
    {
        if (!_overlay.TryGetTextAnchor(label, args, viewer, matrix, out var anchor, out var below, out var tier))
            return;

        var priority = tier * 3 + (action ? 2 : IsCaution(label.Type) ? 0 : 1);
        _visible.Add(new WorldLabel(label, anchor, below, priority, _visible.Count, action));
    }

    private static bool IsCaution(PopupType type) => type is PopupType.SmallCaution or PopupType.MediumCaution
        or PopupType.MediumCautionFloating or PopupType.LargeCaution;

    public void DrawCursor(DrawingHandleScreen handle, float scale, WindowRoot root)
    {
        if (_popups.CursorLabels.Count == 0)
            return;

        Clear();
        var screen = new UIBox2(0, 0, root.PixelWidth, root.PixelHeight);
        scale *= Settings.TextScale;
        foreach (var label in _popups.CursorLabels)
        {
            if (label.InitialPos.Window == root.Window.Id)
                DrawLabel(handle, label, label.InitialPos.Position, screen, scale);
        }
        Clear();
    }

    internal void DrawLabel(DrawingHandleScreen handle, PopupSystem.PopupLabel label,
        Vector2 anchor, UIBox2 screen, float scale, float offset = 0f, float below = 0, bool action = false)
    {
        var alpha = action
            ? Math.Clamp((SunriseFloatingPopupSystem.ActionLifetime - label.TotalTime) / 0.25f, 0, 1)
            : Math.Clamp(2 * (1 - label.TotalTime / PopupSystem.GetPopupLifetime(label)), 0, 1);
        if (alpha <= 0 || string.IsNullOrWhiteSpace(label.Text))
            return;

        var minimal = Settings.Theme == SunrisePopupTheme.Minimal;
        var fonts = minimal ? _minimal : _pixel;
        var font = action && minimal ? _minimalItalic : label.Type switch
        {
            PopupType.Large or PopupType.LargeGreen or PopupType.LargeCaution => fonts[2],
            PopupType.Medium or PopupType.MediumCaution or PopupType.MediumCautionFloating => fonts[1],
            _ => fonts[0],
        };
        var color = IsCaution(label.Type) ? Caution : label.Type == PopupType.LargeGreen ? Color.LightGreen : Color.White;

        var padding = MathF.Ceiling((minimal ? 3 : 5) * scale);
        var lineHeight = font.GetLineHeight(scale);
        // У Boxfont нет курсивного начертания. Оставляем место для наклона с обеих сторон строки.
        var slant = action && !minimal ? 0.16f : 0f;
        var horizontalPadding = padding + MathF.Ceiling(lineHeight * slant / 2);
        var maxWidth = MathF.Floor(MathF.Min(screen.Width - 2 * horizontalPadding, 320 * scale));
        if (maxWidth <= 0)
            return;

        var width = Wrap(label.Text, font, scale, maxWidth) + 2 * horizontalPadding;
        var height = _lines.Count * lineHeight + 2 * padding;
        var gap = (label is PopupSystem.CursorPopupLabel ? 16 : SunriseFloatingPopupOverlay.AnchorGap) * scale;
        if (!Placement.TryPlace(anchor, screen, new Vector2(width, height),
                gap, scale, out var bounds, below, horizontalOffset: offset))
            return;

        _overlay.DrawFrame(handle, bounds, scale, alpha);
        var outline = TextOutline.Default with { Color = Color.Black.WithAlpha(alpha) };
        var y = bounds.Top + padding;
        var original = handle.GetTransform();
        try
        {
            foreach (var line in _lines)
            {
                if (slant != 0)
                {
                    var center = y + lineHeight / 2f;
                    handle.SetTransform(new Matrix3x2(1, 0, -slant, 1, slant * center, 0) * original);
                }

                var x = MathF.Round(bounds.Left + (width - line.Width) / 2);
                handle.DrawString(font, new Vector2(x, y), label.Text.AsSpan(line.Start, line.Length),
                    scale, color.WithAlpha(alpha), outline);
                y += lineHeight;
            }
        }
        finally
        {
            if (slant != 0)
                handle.SetTransform(original);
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
