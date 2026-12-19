using Content.Shared.Chat.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Сообщает, что звук эмоции действительно начал проигрываться.
/// </summary>
[ByRefEvent]
public readonly record struct EmoteSoundPlayedEvent(EntityUid Source, ProtoId<EmotePrototype> Emote);
