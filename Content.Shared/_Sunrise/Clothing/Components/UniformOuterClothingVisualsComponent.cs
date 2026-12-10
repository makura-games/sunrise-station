using Content.Shared.Inventory;
using Robust.Shared.Prototypes;
using Content.Shared.Tag;

namespace Content.Shared._Sunrise.Clothing.Components;

/// <summary>
/// Меняет state одетой вещи в зависимости от того накрыта ли она чем-то или нет
/// </summary>
[RegisterComponent]
public sealed partial class UniformOuterClothingVisualsComponent : Component
{
    /// <summary>
    /// Условия, при выполнении которых одежда считается накрытой.
    /// </summary>
    [DataField]
    public List<ClothingCoverRule> CoverRules = new()
    {
        new() { Slots = SlotFlags.OUTERCLOTHING },
    };

    /// <summary>
    /// State, используемый когда поверх что-то надето.
    /// </summary>
    [DataField]
    public string CoveredState = "covered-equipped-INNERCLOTHING";

    /// <summary>
    /// State, используемый когда сверху пусто.
    /// </summary>
    [DataField]
    public string? UncoveredState;
}

[DataDefinition]
public sealed partial record ClothingCoverRule
{
    /// <summary>
    /// Маска слота инвентаря, который проверяется, чтобы считать вещь прикрытой.
    /// </summary>
    [DataField(required: true)]
    public SlotFlags Slots = SlotFlags.NONE;

    /// <summary>
    /// Тег для предмета в проверяемом слоте, если null подходит любая вещь.
    /// </summary>
    [DataField]
    public ProtoId<TagPrototype>? RequiredTag;
}
