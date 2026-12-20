using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>Прототип слоёв раскрытого культиста и слотов, скрывающих свечение рук.</summary>
[Prototype]
public sealed partial class ClockworkRevealVisualsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public Dictionary<ClockworkRevealLayer, PrototypeLayerData> Layers = new();

    [DataField(required: true)]
    public string GlovesSlot = default!;

    [DataField(required: true)]
    public string OuterClothingSlot = default!;
}

public enum ClockworkRevealLayer : byte
{
    LeftArm,
    RightArm,
    Halo,
}
