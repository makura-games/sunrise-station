using Content.Server._Sunrise.Presets;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server._Sunrise.Voting.Prototypes;

[Prototype]
public sealed partial class GameVotingPoolPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Задаёт категории.
    /// </summary>
    [DataField]
    public Dictionary<string, List<string>> Categories { get; private set; } = new();

    /// <summary>
    /// Задаёт список для голосования. Должен содержать название категории и ID пула.
    /// </summary>
    [DataField]
    public Dictionary<string, List<ProtoId<GamePresetPoolPrototype>>> PresetPools { get; private set; } = new();
}
