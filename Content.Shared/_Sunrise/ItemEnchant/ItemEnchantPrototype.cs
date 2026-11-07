using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ItemEnchant;

[Prototype]
public sealed partial class ItemEnchantPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Localized name of the enchantment.
    /// </summary>
    [DataField(required: true)]
    public LocId Name = string.Empty;

    /// <summary>
    /// Localized description of the enchantment effect.
    /// </summary>
    [DataField]
    public LocId Description = string.Empty;

    /// <summary>
    /// Icon representing this enchantment.
    /// </summary>
    [DataField]
    public SpriteSpecifier? Icon;

    /// <summary>
    /// Sound played when this enchantment is applied.
    /// </summary>
    [DataField]
    public SoundSpecifier? ApplySound;

    /// <summary>
    /// Sound played when this enchantment is removed.
    /// </summary>
    [DataField]
    public SoundSpecifier? RemoveSound;

    /// <summary>
    /// Color tint applied to the item sprite or visualizer while enchanted.
    /// </summary>
    [DataField]
    public Color? VisualColor;

    /// <summary>
    /// Cult power cost required to apply this enchantment.
    /// </summary>
    [DataField]
    public int PowerCost = 0;

    /// <summary>
    /// Channel duration required to apply this enchantment.
    /// </summary>
    [DataField]
    public TimeSpan CastDelay = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Visual overlay state name applied to the item sprite while enchanted.
    /// </summary>
    [DataField]
    public string? OverlayState;

    /// <summary>
    /// In-hand and equipped sprite state prefix while enchanted.
    /// </summary>
    [DataField]
    public string? InhandPrefix;

    /// <summary>
    /// Whether this enchantment grants an action to the holder.
    /// </summary>
    [DataField]
    public bool GrantSelfAction;

    /// <summary>
    /// Base charge capacity granted by this enchantment.
    /// </summary>
    [DataField]
    public int Charges = 1;

    /// <summary>
    /// Components dynamically added to the item while enchanted.
    /// </summary>
    [DataField]
    public ComponentRegistry Components = new();
}
