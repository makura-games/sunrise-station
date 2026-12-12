using Robust.Shared.Prototypes;

namespace Content.Shared.Chemistry.Reagent;

public sealed partial class ReagentPrototype
{
    [DataField]
    public ReagentIntoxicationMusic? IntoxicationMusic;
}

[DataDefinition]
public sealed partial class ReagentIntoxicationMusic
{
    [DataField(required: true)]
    public EntProtoId StatusEffect;

    [DataField(required: true)]
    public EntProtoId MusicTape;
}
