using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.WorldConversion;

/// <summary>Карта замен, оформление и эффекты запускаемой волны конверсии.</summary>
[Prototype]
public sealed partial class WorldConversionWavePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public ProtoId<WorldConversionMapPrototype> ConversionMap;

    [DataField]
    public WorldConversionWaveSettings Settings = new();
}
