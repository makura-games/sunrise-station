using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.RadialConstruction;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RadialBuilderMaterialComponent : Component
{
    /// <summary>
    /// Recipe category available from this material.
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public string Category = string.Empty;

    /// <summary>
    /// Whitelist of users allowed to construct using this material.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityWhitelist? Whitelist;
}

[NetSerializable, Serializable]
public enum RadialConstructionUiKey : byte
{
    Key
}
