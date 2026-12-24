using Content.Shared.Mining;
using Content.Shared.Random;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.OreVents;

/// <summary>
/// Руды, которые ещё не достались жилам этой карты. Появляется на карте вместе с первой жилой.
/// </summary>
[RegisterComponent, Access(typeof(OreVentSystem))]
public sealed partial class OreVentPoolComponent : Component
{
    /// <summary>
    /// Для каждой колоды - скольким ещё жилам должна достаться каждая руда.
    /// </summary>
    [ViewVariables]
    public Dictionary<ProtoId<WeightedRandomOrePrototype>, Dictionary<ProtoId<OrePrototype>, float>> Decks = new();
}
