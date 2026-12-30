using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared.Weapons.Melee.Events;

[Serializable, NetSerializable]
public sealed partial class DisarmAttackEvent : AttackEvent // Sunrise edit - данные саморазоружения вынесены в partial-класс
{
    public NetEntity? Target;

    // Sunrise edit start - проверяем ожидаемый предмет саморазоружения
    public DisarmAttackEvent(NetEntity? target, NetCoordinates coordinates,
        NetEntity? expectedItem = null) : base(coordinates)
    // Sunrise edit end
    {
        Target = target;
        ExpectedItem = expectedItem; // Sunrise added - сверяем предмет в активной руке
    }
}
