using System.Numerics;

namespace Content.Client._Sunrise.Popups;

/// <summary>
/// Прямоугольники одного прохода камеры. По горизонтали смещаем только у границы экрана,
/// чтобы при пересечении персонажей плашка не перескакивала на соседнюю цель.
/// </summary>
internal sealed class SunrisePopupPlacement
{
    private readonly List<UIBox2> _occupied = new();
    public bool AvoidOverlap { get; set; } = true;
    private readonly Dictionary<Vector2, (UIBox2 Bounds, float Gap)> _columns = new();

    public void Clear()
    {
        _occupied.Clear();
        _columns.Clear();
    }

    public void Reserve(UIBox2 bounds)
    {
        // Сортировка по верхней границе позволяет искать место в обе стороны за один проход.
        var index = _occupied.Count;
        while (index > 0 && _occupied[index - 1].Top > bounds.Top)
            index--;
        _occupied.Insert(index, bounds);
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
        for (var i = _occupied.Count - 1; i >= 0; i--)
        {
            var other = _occupied[i];
            // Во время анимации группа уже видна при зазоре в один пиксель.
            // Сохраняем этот зазор, чтобы соседняя строка не перескакивала через всю группу.
            if (other.Top > bottom || other.Bottom < bottom - size.Y ||
                other.Right + spacing <= left || other.Left >= right + spacing)
                continue;

            bottom = other.Top - spacing;
        }

        // Не вытесняем второстепенные числа далеко от цели при переполнении столбца.
        var limit = 120f * scale;
        if (!below && numeric && preferred - bottom > limit)
            return false;

        var top = bottom - size.Y;
        if (below || top < screen.Top)
        {
            top = MathF.Max(screen.Top, MathF.Round(MathF.Max(anchor.Y, belowAnchor) + gap));
            var initial = top;
            if (below)
                top = MathF.Max(top, previous.Bounds.Bottom + spacing);
            foreach (var other in _occupied)
            {
                if (other.Top > top + size.Y)
                    break;
                if (other.Bottom < top || other.Right + spacing <= left || other.Left >= right + spacing)
                    continue;

                top = other.Bottom + spacing;
            }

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
