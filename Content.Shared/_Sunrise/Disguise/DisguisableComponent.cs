using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Disguise;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class DisguisableComponent : Component
{
    /// <summary>
    /// Prototypes available for disguising as.
    /// </summary>
    [DataField(required: true)]
    public List<EntProtoId> DisguisePrototypes = new();

    /// <summary>
    /// Current active disguise prototype.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId? ActiveDisguise;

    /// <summary>
    /// Original entity name before disguise.
    /// </summary>
    [DataField]
    public string? OriginalName;

    /// <summary>
    /// Original entity description before disguise.
    /// </summary>
    [DataField]
    public string? OriginalDescription;

    /// <summary>
    /// Состояние крепления до первой маскировки текущего цикла.
    /// </summary>
    [DataField]
    public bool? OriginalStrapEnabled;

    /// <summary>
    /// Whether taking damage reveals the disguise.
    /// </summary>
    [DataField]
    public bool RevealOnDamage = true;

    /// <summary>
    /// Whether unanchoring reveals the disguise.
    /// </summary>
    [DataField]
    public bool RevealOnUnanchor = true;

    /// <summary>
    /// Whether interacting with another item reveals the disguise.
    /// </summary>
    [DataField]
    public bool RevealOnInteractUsing = true;
}

[Serializable, NetSerializable]
public enum DisguiseVisuals : byte
{
    Disguised,
    PrototypeId
}
