using System.Linq;
using Robust.Shared.Containers;

namespace Content.Shared.Delivery;

// Расширение системы доставки для размещения содержимого письма в основной руке и обёртки в соседней.
public abstract partial class SharedDeliverySystem
{
    /// <summary>
    /// Извлекает содержимое вскрытого почтового отправления: если отправление было в руке,
    /// заменяет его первым предметом в той же руке, а пустую обёртку кладёт в соседнюю свободную руку.
    /// </summary>
    /// <param name="ent">Сущность почтового отправления.</param>
    /// <param name="user">Игрок, вскрывающий отправление.</param>
    /// <param name="container">Контейнер с содержимым отправления.</param>
    /// <param name="wasHeld">Находилось ли отправление в руке игрока до вскрытия.</param>
    private void EjectOpenedDeliveryToHands(
        Entity<DeliveryComponent> ent,
        EntityUid user,
        BaseContainer container,
        bool wasHeld)
    {
        var contents = container.ContainedEntities.ToArray();
        if (contents.Length == 0)
        {
            if (wasHeld)
                _hands.TryDrop(user, ent);

            return;
        }

        for (var i = 0; i != contents.Length; i++)
        {
            if (i == 0 && wasHeld)
            {
                if (!_hands.TryPickupReplacing(user, contents[i], ent))
                {
                    _hands.TryDrop(user, ent);
                    _hands.PickupOrDrop(user, contents[i]);
                }
            }
            else
            {
                _hands.PickupOrDrop(user, contents[i]);
            }
        }

        if (wasHeld)
            _hands.TryPickupAnyHand(user, ent);
    }
}
