using Content.Shared.Whitelist;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Shared.Armor;

/// <summary>
///     Used on outerclothing to allow use of suit storage
/// </summary>
[RegisterComponent]
public sealed partial class AllowSuitStorageComponent : Component
{
    /// <summary>
    /// Whitelist for what entities are allowed in the suit storage slot.
    /// </summary>
    // Sunrise edit start - объединяем whitelist родительских прототипов по полям,
    // чтобы базовое разрешение струнных инструментов не затирало специализированные
    // ограничения (GasTank) и наоборот
    [DataField, AlwaysPushInheritance]
    // Sunrise edit end
    public EntityWhitelist Whitelist = new()
    {
        Components = new[] {"Item"}
    };
}
