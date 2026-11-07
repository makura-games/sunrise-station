using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.FactionWorkshop;

/// <summary>
/// Прототип фракции для привязки пулов ресурсов (например, энергии мастерской).
/// </summary>
[Prototype]
public sealed partial class SunriseFactionPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;
}
