using Content.Shared.Inventory;

namespace Content.Shared._Sunrise.Clothing.Components;

/// <summary>
/// Меняет state одетой вещи в зависимости от того накрыта ли она чем-то или нет
/// </summary>
[RegisterComponent]
public sealed partial class UniformOuterClothingVisualsComponent : Component
{
    /// <summary>
    /// Слоты, при занятии которых одежда считается накрытой.
    /// </summary>
    [DataField]
    public SlotFlags CoverSlots = SlotFlags.OUTERCLOTHING;

    /// <summary>
    /// State, используемый когда поверх что-то надето.
    /// </summary>
    [DataField]
    public string CoveredState = "covered-equipped-INNERCLOTHING";

    /// <summary>
    /// State, используемый когда сверху пусто.
    /// </summary>
    [DataField]
    public string UncoveredState = "equipped-INNERCLOTHING";
}
