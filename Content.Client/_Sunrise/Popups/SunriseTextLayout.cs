using System.Text;
using Robust.Client.Graphics;

namespace Content.Client._Sunrise.Popups;

internal sealed class SunriseTextLayout
{
    internal readonly record struct Line(int Start, int Length, float Width);
    internal readonly List<Line> Lines = new();
    private (string Text, Font Font, float Scale, float Width)? _key;
    private float _width;

    internal float Measure(string text, Font font, float scale, float maxWidth)
    {
        var key = (text, font, scale, maxWidth);
        if (_key != key)
        {
            _width = Wrap(text, font, scale, maxWidth);
            _key = key;
        }

        return _width;
    }

    // Сохраняем диапазоны исходной строки без выделения подстрок на каждом кадре.
    private float Wrap(string text, Font font, float scale, float maxWidth)
    {
        Lines.Clear();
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
            Lines.Add(new Line(start, end - start, length));
            widest = MathF.Max(widest, length);
            space = -1;
        }
    }
}
