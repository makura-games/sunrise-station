using Content.Shared.Whitelist;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Medical.Healing;

public sealed partial class HealingComponent
{
    /// <summary>
    /// Фильтр пользователя, которому разрешено применять этот предмет для лечения или ремонта.
    /// </summary>
    [DataField]
    public EntityWhitelist? UserWhitelist;

    /// <summary>
    /// Фильтр цели, к которой разрешено применять этот предмет.
    /// </summary>
    [DataField]
    public EntityWhitelist? TargetWhitelist;

    /// <summary>
    /// Сколько единиц стака требуется для старта и списывается при одном применении.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int StackCost = 1;

    /// <summary>
    /// Ключ локализации предупреждения при нехватке единиц в стаке (параметр <c>count</c>).
    /// </summary>
    [DataField]
    public LocId? InsufficientStackPopup;
}
