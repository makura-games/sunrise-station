using Content.Server._Sunrise.Presets;
using Content.Server._Sunrise.Voting.Modules;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server._Sunrise.Voting.Prototypes;

[Prototype]
public sealed partial class GameVotingPoolPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public List<GamePresetPoolCondition> Conditions { get; private set; } = new();

    /// <summary>
    /// Задаёт категории.
    /// </summary>
    [DataField]
    public Dictionary<string, List<string>> Categories { get; private set; } = new();

    /// <summary>
    /// Задаёт список для голосования. Должен содержать название категории и ID пула.
    /// </summary>
    [DataField]
    public Dictionary<string, List<GameVotingCategory>> PresetPools { get; private set; } = new();
}

[DataDefinition]
public sealed partial class GameVotingCategory
{
    [DataField(required: true)]
    public List<ProtoId<GamePresetPoolPrototype>> Pools { get; private set; } = new();

    [DataField]
    public List<GamePresetPoolCondition> Conditions { get; private set; } = new();
}
