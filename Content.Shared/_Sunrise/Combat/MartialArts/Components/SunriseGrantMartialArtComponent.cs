using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Components;

public enum MartialGrantMode : byte { Body, Equipped, Implant, Role }
public enum MartialReplacePolicy : byte { Reject, Override }

[RegisterComponent]
public sealed partial class SunriseGrantMartialArtComponent : Component
{
    [DataField(required: true)] public ProtoId<MartialArtPrototype> Style;
    [DataField] public MartialGrantMode GrantMode;
    [DataField] public HashSet<string> Slots = [];
    [DataField] public bool Restricted;
    [DataField] public int Priority;
    [DataField] public bool RemoveOnUnequip = true;
    [DataField] public MartialReplacePolicy ReplacePolicy;

    public EntityUid? Recipient;
}
