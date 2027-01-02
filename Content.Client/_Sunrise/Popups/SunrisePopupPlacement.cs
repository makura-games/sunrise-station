using System.Numerics;

namespace Content.Client._Sunrise.Popups;

/// <summary>
/// Прямоугольники одного прохода камеры. По горизонтали смещаем только у границы экрана,
/// чтобы при пересечении персонажей плашка не перескакивала на соседнюю цель.
/// </summary>
internal sealed class SunrisePopupPlacement
{
    private const int RowHeight = 32;
    private readonly Dictionary<int, List<UIBox2>> _rows = new();
    private readonly Stack<List<UIBox2>> _spareRows = new();
    public bool AvoidOverlap { get; set; } = true;
    private readonly Dictionary<Vector2, (UIBox2 Bounds, float Gap)> _columns = new();

    public void Clear()
    {
        foreach (var row in _rows.Values)
        {
            row.Clear();
            _spareRows.Push(row);
        }
        _rows.Clear();
        _columns.Clear();
    }

    private static int Row(float y) => (int) MathF.Floor(y / RowHeight);

    public void Reserve(UIBox2 bounds)
    {
        // Отдельные полосы экрана позволяют обходиться без сортировки всех плашек.
        var last = Row(bounds.Bottom);
        for (var i = Row(bounds.Top); i <= last; i++)
        {
            if (!_rows.TryGetValue(i, out var row))
                _rows.Add(i, row = _spareRows.TryPop(out var spare) ? spare : new List<UIBox2>());
            row.Add(bounds);
        }
    }

    private float FindSpace(float edge, float height, float left, float right, float spacing, float limit, bool above)
    {
        // После сдвига проверяем новое место. Каждый шаг проходит за границу препятствия.
        while (above ? edge >= limit : edge <= limit)
        {
            var top = above ? edge - height : edge;
            var bottom = above ? edge : edge + height;
            var next = edge;
            var last = Row(bottom);
            for (var i = Row(top); i <= last; i++)
            {
                if (!_rows.TryGetValue(i, out var row))
                    continue;

                foreach (var other in row)
                {
                    if (other.Top > bottom || other.Bottom < top ||
                        other.Right + spacing <= left || other.Left >= right + spacing)
                        continue;

                    next = above ? MathF.Min(next, other.Top - spacing) : MathF.Max(next, other.Bottom + spacing);
                }
            }

            if (next == edge)
                break;
            edge = next;
        }
        return edge;
    }

    public bool TryPlace(Vector2 anchor, UIBox2 screen, Vector2 size, float gap, float scale,
        out UIBox2 bounds, float belowAnchor = 0, bool numeric = false, float horizontalOffset = 0)
    {
        bounds = default;
        if (size.X <= 0 || size.Y <= 0 || size.X > screen.Width || size.Y > screen.Height)
            return false;

        var left = Math.Clamp(MathF.Round(anchor.X + horizontalOffset - size.X / 2), screen.Left, screen.Right - size.X);
        var right = left + size.X;
        var spacing = MathF.Ceiling(2 * scale);
        var bottom = MathF.Min(screen.Bottom, MathF.Round(anchor.Y - gap));
        var preferred = bottom;
        // Узкое число не должно попасть в просвет под широкой плашкой той же цели.
        // При анимации учитываем только элементы, расположенные ближе к спрайту.
        var follows = _columns.TryGetValue(anchor, out var previous) && previous.Gap <= gap;
        var below = follows && previous.Bounds.Top >= anchor.Y;
        if (follows && !below)
            bottom = MathF.Min(bottom, previous.Bounds.Top - spacing);
        var limit = 120f * scale;
        if (!below)
        {
            var min = numeric ? MathF.Max(screen.Top + size.Y, preferred - limit) : screen.Top + size.Y;
            bottom = FindSpace(bottom, size.Y, left, right, spacing, min, true);
        }

        if (!below && numeric && preferred - bottom > limit)
            return false;

        var top = bottom - size.Y;
        if (below || top < screen.Top)
        {
            top = MathF.Max(screen.Top, MathF.Round(MathF.Max(anchor.Y, belowAnchor) + gap));
            var initial = top;
            if (below)
                top = MathF.Max(top, previous.Bounds.Bottom + spacing);
            var max = numeric ? MathF.Min(screen.Bottom - size.Y, initial + limit) : screen.Bottom - size.Y;
            top = FindSpace(top, size.Y, left, right, spacing, max, false);

            if (top + size.Y > screen.Bottom || numeric && top - initial > limit)
                return false;
        }

        bounds = new UIBox2(left, top, right, top + size.Y);
        _columns[anchor] = (bounds, gap);
        if (AvoidOverlap)
            Reserve(bounds);
        return true;
    }
}
