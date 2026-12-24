using System.Numerics;

namespace Content.Client._Sunrise.Graphics;

/// <summary>
/// Грубая маска цели отрисовки: цель поделена на квадратные ячейки, и по ним быстро видно,
/// задевает ли прямоугольник хотя бы одну отмеченную область.
/// </summary>
public sealed class CellMask
{
    private bool[] _cells = [];
    private Vector2i _count;
    private float _cellSize = 1f;

    /// <summary>
    /// Снимает все отметки и подгоняет маску под размер цели. Оба размера в пикселях.
    /// </summary>
    public void Reset(Vector2i size, int cellSize)
    {
        _cellSize = cellSize;
        _count = size / cellSize + Vector2i.One;

        var length = _count.X * _count.Y;
        if (_cells.Length < length)
            _cells = new bool[length];
        else
            Array.Clear(_cells);
    }

    /// <summary>
    /// Отмечает все ячейки, которых касается прямоугольник.
    /// </summary>
    public void Mark(Box2 box)
    {
        var (min, max) = GetCells(box);
        for (var y = min.Y; y <= max.Y; y++)
        {
            for (var x = min.X; x <= max.X; x++)
            {
                _cells[y * _count.X + x] = true;
            }
        }
    }

    /// <summary>
    /// Касается ли прямоугольник хотя бы одной отмеченной ячейки.
    /// </summary>
    public bool Intersects(Box2 box)
    {
        var (min, max) = GetCells(box);
        for (var y = min.Y; y <= max.Y; y++)
        {
            for (var x = min.X; x <= max.X; x++)
            {
                if (_cells[y * _count.X + x])
                    return true;
            }
        }

        return false;
    }

    private (Vector2i Min, Vector2i Max) GetCells(Box2 box)
    {
        var min = Vector2i.ComponentMax(Vector2i.Zero, (box.BottomLeft / _cellSize).Floored());
        var max = Vector2i.ComponentMin(_count - Vector2i.One, (box.TopRight / _cellSize).Floored());
        return (min, max);
    }
}
