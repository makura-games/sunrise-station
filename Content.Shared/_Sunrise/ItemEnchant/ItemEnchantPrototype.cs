using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ItemEnchant;

[Prototype]
public sealed partial class ItemEnchantPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Локализованное имя чар.
    /// </summary>
    [DataField(required: true)]
    public LocId Name = string.Empty;

    /// <summary>
    /// Локализованное описание эффекта чар.
    /// </summary>
    [DataField]
    public LocId Description = string.Empty;

    /// <summary>
    /// Иконка чар.
    /// </summary>
    [DataField]
    public SpriteSpecifier? Icon;

    /// <summary>
    /// Звук наложения чар.
    /// </summary>
    [DataField]
    public SoundSpecifier? ApplySound;

    /// <summary>
    /// Звук снятия чар.
    /// </summary>
    [DataField]
    public SoundSpecifier? RemoveSound;

    /// <summary>
    /// Стоимость наложения чар в энергии настроенной фракции.
    /// </summary>
    [DataField]
    public int PowerCost = 0;

    /// <summary>
    /// Длительность подготовки наложения чар.
    /// </summary>
    [DataField]
    public TimeSpan CastDelay = TimeSpan.FromSeconds(3);

    /// <summary>
    /// RSI-ресурс слоя зачарования. Используется вместе с OverlayState.
    /// </summary>
    [DataField]
    public ResPath? OverlayRsi;

    /// <summary>
    /// Имя состояния слоя зачарования в OverlayRsi.
    /// </summary>
    [DataField]
    public string? OverlayState;

    /// <summary>
    /// Префикс спрайта в руке и на теле при активных чарах.
    /// </summary>
    [DataField]
    public string? InhandPrefix;

    /// <summary>
    /// Начальное число зарядов чар; должно быть положительным.
    /// </summary>
    [DataField]
    public int Charges = 1;

    /// <summary>
    /// Компоненты, добавляемые предмету на время действия чар.
    /// </summary>
    [DataField]
    public ComponentRegistry Components = new();

    /// <summary>Расходует один заряд после применения EntityEffectMelee к выбранным целям.</summary>
    [DataField]
    public bool ConsumeOnMeleeEffect;
}
