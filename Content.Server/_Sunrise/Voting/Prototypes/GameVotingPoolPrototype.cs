using Content.Server._Sunrise.Presets;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server._Sunrise.Voting.Prototypes;

/// <summary>
/// Конфигурация категорий и этапов предустановленного голосования.
/// </summary>
[Prototype]
public sealed partial class GameVotingPoolPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public Dictionary<string, List<string>> Categories { get; private set; } = new();

    [DataField]
    public Dictionary<string, List<ProtoId<GamePresetPoolPrototype>>> PresetPools { get; private set; } = new();
}
