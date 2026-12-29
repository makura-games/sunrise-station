using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared.Weapons.Melee.Events;

[Serializable, NetSerializable]
public sealed class DisarmAttackEvent : AttackEvent
{
    public NetEntity? Target;
    public NetEntity? ExpectedItem;

    public DisarmAttackEvent(NetEntity? target, NetCoordinates coordinates, NetEntity? expectedItem = null) : base(coordinates)
    {
        Target = target;
        ExpectedItem = expectedItem;
    }
}
