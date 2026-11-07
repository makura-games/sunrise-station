using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ItemEnchant;

/// <summary>
/// Tracks an active enchantment on an item, including remaining charges and attached components.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ActiveItemEnchantComponent : Component
{
    /// <summary>
    /// Prototype ID of the active enchantment.
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public ProtoId<ItemEnchantPrototype> EnchantId = default!;

    /// <summary>
    /// Remaining charges before the enchantment expires.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int RemainingCharges = 1;

    /// <summary>
    /// Maximum charges granted by this enchantment.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int MaxCharges = 1;

    /// <summary>
    /// Original in-hand sprite prefix before enchantment.
    /// </summary>
    [DataField]
    public string? OriginalHeldPrefix;

    /// <summary>
    /// Original equipped sprite prefix before enchantment.
    /// </summary>
    [DataField]
    public string? OriginalEquippedPrefix;

    /// <summary>
    /// Component names added by this enchantment that must be removed upon expiration.
    /// </summary>
    [DataField]
    public HashSet<string> AddedComponents = new();
}
