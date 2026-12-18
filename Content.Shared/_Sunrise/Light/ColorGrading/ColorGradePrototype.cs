using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Light.ColorGrading;

/// <summary>
/// Цветокоррекция всего обзора; сейчас её задают уровни тревоги станции.
/// </summary>
[Prototype]
public sealed partial class ColorGradePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Множитель всех цветов. Чуть отличный от белого, например "#fff4e8" для тёплого света.
    /// </summary>
    [DataField]
    public Color Tint = Color.White;

    /// <summary>
    /// Добавляется к тёмным цветам и сходит на нет к белому: тени окрашиваются, светлое остаётся чистым.
    /// Держать тёмным, "#0a0000" уже даёт заметно красные тени.
    /// </summary>
    [DataField]
    public Color Shadows = Color.Black;

    /// <summary>
    /// 1 — без изменений, ниже 1 — цвета блёкнут, выше 1 — насыщеннее.
    /// </summary>
    [DataField]
    public float Saturation = 1f;

    /// <summary>
    /// 1 — без изменений, выше 1 — тёмное и светлое расходятся от среднего серого.
    /// </summary>
    [DataField]
    public float Contrast = 1f;
}
