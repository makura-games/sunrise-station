using Robust.Shared.Map;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Weapons.Melee.Events;

public sealed partial class DisarmAttackEvent
{
    /// <summary>Сервер сверяет предмет в руке с тем, который клиент сбрасывал.</summary>
    public NetEntity? ExpectedItem;

    public DisarmAttackEvent(NetEntity? target, NetCoordinates coordinates, NetEntity expectedItem)
        : this(target, coordinates)
    {
        ExpectedItem = expectedItem;
    }
}
