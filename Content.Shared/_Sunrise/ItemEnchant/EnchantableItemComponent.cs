using Content.Shared._Sunrise.FactionWorkshop;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ItemEnchant;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class EnchantableItemComponent : Component
{
    /// <summary>
    /// Faction power pool queried when enchanting this item.
    /// </summary>
    [DataField]
    public ProtoId<SunriseFactionPrototype> Faction = "Clockwork";
    /// <summary>
    /// Currently active enchantment on this item.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<ItemEnchantPrototype>? AppliedEnchant;

    /// <summary>
    /// Optional whitelist of enchantment prototype IDs allowed on this specific item.
    /// If null, any enchantment can be applied.
    /// </summary>
    [DataField, AutoNetworkedField]
    public HashSet<ProtoId<ItemEnchantPrototype>>? AllowedEnchants;

    /// <summary>
    /// List of component names added by the active enchantment so they can be removed on disenchant.
    /// </summary>
    [DataField]
    public HashSet<string> AddedComponents = new();
}
