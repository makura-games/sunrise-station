#pragma warning disable IDE0130 // Пространство имён vanilla-прототипа сохраняется для partial-расширения.
using System.Collections.Generic;
using System.Numerics;
using Robust.Shared.Prototypes;

namespace Content.Shared.Maps;

public sealed partial class ContentTileDefinition
{
    // Sunrise added start - вершины многоугольника для отрисовки диагональных тайлов на карте шаттлов
    /// <summary>
    ///     Вершины тайла в пространстве тайла. Форма должна быть выпуклой.
    /// </summary>
    [DataField]
    public List<Vector2> Vertices = new() { Vector2.Zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
    // Sunrise added end
}
