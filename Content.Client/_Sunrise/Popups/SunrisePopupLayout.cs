using System.Text;
using Robust.Client.Graphics;
using PopupRow = Content.Client._Sunrise.Popups.SunriseFloatingPopupSystem.PopupRow;

namespace Content.Client._Sunrise.Popups;

/// <summary>
/// Размеры одного события в единицах интерфейса до применения анимации.
/// </summary>
internal sealed class SunrisePopupLayout
{
    public const float IconSize = 16;
    public const float IconGap = 3;
    public const float ItemGap = 8;
    private const float Padding = 4;
    private const int Columns = 3;
    private const float MaxWidth = 210;
    private readonly List<Line> _lines = new();
    public IReadOnlyList<Line> Lines => _lines;
    public float Width { get; private set; }
    public float Height => _lines.Count * SunriseFloatingPopupSystem.RowHeight;

    public readonly record struct Line(int Start, int Count, float Width);

    public void Measure(IReadOnlyList<PopupRow> rows, Font font, float uiScale, SunriseDamageSettings settings)
    {
        _lines.Clear();
        Width = 0;
        foreach (var row in rows)
        {
            var advance = 0;
            foreach (var rune in row.Text.EnumerateRunes())
                advance += font.GetCharMetrics(rune, uiScale)?.Advance ?? 0;

            row.ContentWidth = advance / uiScale + (settings.Icons && row.Icon != null ? IconSize + IconGap : 0);
        }

        for (var i = 0; i < rows.Count;)
        {
            var width = rows[i].ContentWidth;
            var count = 1;
            while (count < Columns && i + count < rows.Count &&
                   rows[i].Label == null && rows[i + count].Label == null)
            {
                var next = width + ItemGap + rows[i + count].ContentWidth;
                if (next + 2 * Padding > MaxWidth)
                    break;

                width = next;
                count++;
            }

            _lines.Add(new Line(i, count, width));
            Width = MathF.Max(Width, width + 2 * Padding);
            i += count;
        }
    }
}
