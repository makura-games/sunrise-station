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

    [DataField]
    public string? MusicTape;

    [DataField("way")]
    public string? Way;

    public bool HasSingleSoundSource => (MusicTape is not null) ^ !string.IsNullOrWhiteSpace(Way);
}
