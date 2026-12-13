using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.Popups;

/// <summary>
/// Оформление числовой плашки; не меняет суммы, получателей и игровую механику источника.
/// </summary>
[Prototype]
public sealed partial class SunriseFloatingPopupStylePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Тип урона для автоматического выбора стиля. У лечения, энергии и запасного стиля отсутствует.
    /// </summary>
    [DataField]
    public ProtoId<DamageTypePrototype>? DamageType;

    [DataField]
    public Color AccentColor = Color.LightGray;

    /// <summary>
    /// Иконка плашки. Если она не задана, перед числом выводится локализованная подпись.
    /// </summary>
    [DataField]
    public SpriteSpecifier? Icon;


    /// <summary>
    /// Показывать ли знак «+» перед положительным значением.
    /// </summary>
    [DataField]
    public bool ShowPlusSign = true;

    /// <summary>
    /// Порядок строки внутри одной группы; одинаковые значения дополнительно упорядочиваются по ID типа.
    /// </summary>
    [DataField]
    public int Order;
}
