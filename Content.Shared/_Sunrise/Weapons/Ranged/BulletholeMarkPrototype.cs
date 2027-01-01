using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.Weapons.Ranged;

/// <summary>
/// Вид следа, который попадание оставляет на стене.
/// </summary>
[Prototype]
public sealed partial class BulletholeMarkPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Варианты рисунка, для каждого следа выбирается один из них.
    /// Рисунок должен быть в центре кадра с чётными сторонами, иначе он собьётся с пиксельной сетки.
    /// </summary>
    [DataField(required: true)]
    public List<SpriteSpecifier> Sprites = new();
}
