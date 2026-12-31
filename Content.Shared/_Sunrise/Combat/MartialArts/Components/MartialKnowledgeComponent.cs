using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class MartialKnowledgeComponent : Component
{
    public override bool SendOnlyToOwner => true;

    // Постоянные записи не зависят от времени жизни прочитанной книги.
    public readonly List<MartialGrant> Grants = [];
    [AutoNetworkedField] public ProtoId<MartialArtPrototype>? Active;
    [AutoNetworkedField] public bool Restricted;
    /// <summary>После переноса разума старое тело не активирует источники до возвращения владельца.</summary>
    public bool MindDetached;
}

public readonly record struct MartialGrant(long Id, ProtoId<MartialArtPrototype> Style,
    EntityUid? Source, string? Slot, bool Restricted, int Priority,
    MartialReplacePolicy ReplacePolicy = MartialReplacePolicy.Reject);
