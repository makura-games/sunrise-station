using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Combat.MartialArts.Events;

[Serializable, NetSerializable]
public sealed partial class MartialStudyDoAfterEvent : SimpleDoAfterEvent;

[ByRefEvent]
public readonly record struct MartialKnowledgeChangedEvent(
    ProtoId<MartialArtPrototype>? Previous, ProtoId<MartialArtPrototype>? Active, bool Restricted);
