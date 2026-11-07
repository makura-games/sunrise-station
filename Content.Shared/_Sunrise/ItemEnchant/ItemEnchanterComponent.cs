using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ItemEnchant;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ItemEnchanterComponent : Component
{
    /// <summary>
    /// Enchantment applied by this tool or altar.
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public ProtoId<ItemEnchantPrototype> Enchant = default!;

    /// <summary>
    /// Whitelist of entities allowed to use this enchanter.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityWhitelist? Whitelist;

    /// <summary>
    /// Whether this enchanter is consumed upon use (e.g. single-use scroll or rune).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool ConsumeOnUse = false;

    /// <summary>
    /// Delay required to apply the enchantment.
    /// </summary>
    [DataField]
    public TimeSpan DoAfterDelay = TimeSpan.FromSeconds(2);
}
