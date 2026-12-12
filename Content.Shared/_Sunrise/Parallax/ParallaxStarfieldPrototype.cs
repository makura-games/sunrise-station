using System.Numerics;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.Parallax;

/// <summary>
/// Набор плоскостей звёздного неба, которые клиент рисует одним полноэкранным проходом.
/// Каждая плоскость — бесконечное поле звёзд со своей глубиной, плотностью и стилем.
/// Лежит в Shared, чтобы серверу не нужно было игнорировать этот вид прототипов.
/// </summary>
[Prototype]
public sealed partial class ParallaxStarfieldPrototype : IPrototype
{
    /// <summary>
    /// Максимальное число плоскостей, которое поддерживает шейдер неба.
    /// </summary>
    public const int MaxPlanes = 6;

    /// <summary>
    /// Число цветов палитры, которое поддерживает шейдер неба.
    /// </summary>
    public const int PaletteSize = 5;

    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Плоскости звёзд от дальней к ближней. Используются первые <see cref="MaxPlanes"/>.
    /// </summary>
    [DataField(required: true)]
    public List<StarfieldPlane> Planes = [];

    /// <summary>
    /// Палитра ярких звёзд стиля <see cref="StarfieldStyle.Bloom"/> от холодных к горячим.
    /// </summary>
    // Непустое collection expression для List компилируется в CollectionsMarshal.SetCount, запрещённый sandbox-ом.
    [DataField]
    public List<Color> Palette = new()
    {
        Color.FromHex("#FF8C00"),
        Color.FromHex("#FFA500"),
        Color.FromHex("#FF4500"),
        Color.FromHex("#87CEFA"),
        Color.FromHex("#FFFFFF"),
    };

    /// <summary>
    /// Насколько цвета палитры смешиваются с белым, от 0 до 1.
    /// </summary>
    [DataField]
    public float PaletteWhiteMix = 0.45f;

    /// <summary>
    /// Частота крупного шума плотности в единицах «на метр плоскости». Задаёт размер скоплений и пустот.
    /// </summary>
    [DataField]
    public float ClusterScale = 0.03f;

    /// <summary>
    /// Контраст скоплений: 0 — равномерное поле, 1 — выраженные скопления и пустоты.
    /// </summary>
    [DataField]
    public float ClusterContrast = 0.45f;

    /// <summary>
    /// Конфиги генератора звёзд vanilla, слои с которыми заменяются этим полем.
    /// Замена описана здесь явно, а не спрятана в коде менеджера.
    /// </summary>
    [DataField]
    public List<ResPath> ReplacesGenerated = [];
}

/// <summary>
/// Стиль звёзд плоскости.
/// </summary>
public enum StarfieldStyle : byte
{
    /// <summary>
    /// Редкие цветные звёзды с ядром и мягким ореолом.
    /// </summary>
    Bloom,

    /// <summary>
    /// Плотное поле точечных звёзд одного оттенка.
    /// </summary>
    Point,
}

/// <summary>
/// Одна плоскость звёздного неба.
/// </summary>
[DataDefinition]
public sealed partial class StarfieldPlane
{
    /// <summary>
    /// Множитель параллакса. 1 — плоскость привязана к камере, 0 — к миру.
    /// <see langword="null"/> — берётся slowness слоя.
    /// </summary>
    [DataField]
    public float? Slowness;

    /// <summary>
    /// Постоянный дрейф плоскости в метрах в секунду.
    /// </summary>
    [DataField]
    public Vector2 Scrolling;

    /// <summary>
    /// Стиль звёзд.
    /// </summary>
    [DataField]
    public StarfieldStyle Style = StarfieldStyle.Bloom;

    /// <summary>
    /// Размер ячейки звёздной сетки в метрах плоскости. В ячейке не больше одной звезды.
    /// </summary>
    [DataField]
    public float CellSize = 0.125f;

    /// <summary>
    /// Вероятность звезды в ячейке.
    /// </summary>
    [DataField]
    public float Density = 0.002f;

    /// <summary>
    /// Минимальный и максимальный радиус звезды в экранных пикселях. Не зависит от зума.
    /// </summary>
    [DataField]
    public Vector2 Radius = new(3.2f, 4f);

    /// <summary>
    /// Чем больше, тем реже встречаются крупные звёзды.
    /// </summary>
    [DataField]
    public float SizeExponent = 11f;

    /// <summary>
    /// Множитель яркости.
    /// </summary>
    [DataField]
    public float Brightness = 1f;

    /// <summary>
    /// Множитель непрозрачности.
    /// </summary>
    [DataField]
    public float Opacity = 1f;

    /// <summary>
    /// Скорость мерцания.
    /// </summary>
    [DataField]
    public float TwinkleSpeed = 3f;

    /// <summary>
    /// Глубина мерцания.
    /// </summary>
    [DataField]
    public float TwinkleAmount = 0.6f;

    /// <summary>
    /// Цвет звёзд стиля <see cref="StarfieldStyle.Point"/>.
    /// </summary>
    [DataField]
    public Color Color = Color.FromHex("#F2F4F8");

    /// <summary>
    /// Показатель распределения яркости точечных звёзд. Чем больше, тем больше тусклых звёзд.
    /// </summary>
    [DataField]
    public float BrightnessExponent = 26f;
}
