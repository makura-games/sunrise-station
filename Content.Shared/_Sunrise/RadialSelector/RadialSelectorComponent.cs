using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.RadialSelector;

/// <summary>
/// Universal component providing a radial selection menu for an entity (e.g. ritual daggers, slabs, spell selectors).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RadialSelectorComponent : Component
{
    /// <summary>
    /// Static list of entity prototypes that can be selected from this radial menu.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<EntProtoId> Prototypes = new();

    /// <summary>
    /// Background highlight color applied to all buttons in this radial selector.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color? ButtonModulate;

    /// <summary>
    /// Optional whitelist required for a user to open this radial selector.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityWhitelist? Whitelist;

    /// <summary>
    /// Verb activation text shown in the right-click context menu, if any.
    /// </summary>
    [DataField, AutoNetworkedField]
    public LocId? VerbText;

    /// <summary>
    /// Sound played when an item is selected from this radial selector.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string? SelectSound;
}

[Serializable, NetSerializable]
public enum RadialSelectorUiKey : byte
{
    Key,
}
