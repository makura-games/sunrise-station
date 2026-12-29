using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Привязывает группу звучащих эмоций к одному оркестру частиц.
/// </summary>
[Prototype]
public sealed partial class EmoteParticleVisualsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public HashSet<ProtoId<EmotePrototype>> Emotes = [];

    /// <summary>Оркестр, который проигрывается, когда начинается звук одной из эмоций.</summary>
    [DataField(required: true)]
    public ProtoId<ParticleOrchestraPrototype> Orchestra;
}
