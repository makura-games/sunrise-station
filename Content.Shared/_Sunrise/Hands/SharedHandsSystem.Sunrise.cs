using Content.Shared.Hands.Components;
using Content.Shared.Item;
using Content.Shared.Sound.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.Hands.EntitySystems;

public abstract partial class SharedHandsSystem
{
    // Отвечает за замену удерживаемых в руках предметов и размещение результатов переработки.

    [Dependency] private INetManager _net = default!;

    /// <summary>
    /// Отключает звук автоподбора на клиенте у предсказанной сущности, чтобы избежать его обрыва при синхронизации с сервером.
    /// </summary>
    /// Сущность, помещаемая в руку.</param>
    private void SuppressClientPickupSound(EntityUid entity)
    {
        if (_net.IsClient && TryComp<EmitSoundOnPickupComponent>(entity, out var pickupSound))
            pickupSound.Sound = null;
    }

    /// <summary>
    /// Проверяет без изменения состояния руки, можно ли подобрать новый предмет на место заменяемой сущности или в любую свободную руку.
    /// </summary>
    /// <param name="uid">Идентификатор сущности с руками.</param>
    /// <param name="newEntity">Новый предмет, который планируется положить в руку.</param>
    /// <param name="replacedEntity">Старый предмет, который может быть удалён из руки.</param>
    /// <param name="checkActionBlocker">Проверять ли блокировщики действий.</param>
    /// <param name="handsComp">Компонент рук.</param>
    /// <param name="item">Компонент подбираемого предмета.</param>
    /// <returns>Возвращает true, если предмет можно положить в руку.</returns>
    public bool CanPickupReplacing(
        EntityUid uid,
        EntityUid newEntity,
        EntityUid? replacedEntity,
        bool checkActionBlocker = true,
        HandsComponent? handsComp = null,
        ItemComponent? item = null)
    {
        if (!Resolve(uid, ref handsComp, false) || !Resolve(newEntity, ref item, false))
            return false;

        if (replacedEntity != null
            && IsHolding((uid, handsComp), replacedEntity.Value, out var heldHand)
            && ContainerSystem.TryGetContainer(uid, heldHand, out var handContainer)
            && ContainerSystem.CanRemove(replacedEntity.Value, handContainer))
        {
            return true;
        }

        return CanPickupAnyHand(uid, newEntity, checkActionBlocker, handsComp: handsComp, item: item);
    }

    /// <summary>
    /// Подбирает новый предмет в руку, освобождая её от заменяемой сущности, если та находится в руках.
    /// </summary>
    /// <param name="uid">Идентификатор сущности с руками.</param>
    /// <param name="newEntity">Новый предмет, который нужно положить в руку.</param>
    /// <param name="replacedEntity">Старый предмет, который удаляется и заменяется новым.</param>
    /// <param name="checkActionBlocker">Проверять ли блокировщики действий.</param>
    /// <param name="animateUser">Проигрывать ли анимацию у владельца рук.</param>
    /// <param name="animate">Проигрывать ли анимацию подбора предмета.</param>
    /// <param name="handsComp">Компонент рук.</param>
    /// <param name="item">Компонент подбираемого предмета.</param>
    /// <returns>Возвращает true, если предмет удалось положить в руку.</returns>
    public bool TryPickupReplacing(
        EntityUid uid,
        EntityUid newEntity,
        EntityUid? replacedEntity,
        bool checkActionBlocker = true,
        bool animateUser = false,
        bool animate = true,
        HandsComponent? handsComp = null,
        ItemComponent? item = null)
    {
        if (!Resolve(uid, ref handsComp, false) || !Resolve(newEntity, ref item, false))
            return false;

        if (replacedEntity != null
            && IsHolding((uid, handsComp), replacedEntity.Value, out var heldHand)
            && ContainerSystem.TryGetContainer(uid, heldHand, out var handContainer)
            && ContainerSystem.CanRemove(replacedEntity.Value, handContainer))
        {
            if (ContainerSystem.Remove(replacedEntity.Value, handContainer, force: true))
            {
                SuppressClientPickupSound(newEntity);

                if (TryPickup(uid, newEntity, heldHand, checkActionBlocker, animateUser, animate: false, handsComp, item))
                    return true;

                // Откат: возвращаем старый предмет в руку, если подобрать новый не удалось.
                ContainerSystem.Insert(replacedEntity.Value, handContainer, force: true);
            }
        }

        return TryPickupAnyHand(uid, newEntity, checkActionBlocker, animateUser, animate, handsComp, item);
    }

    /// <summary>
    /// Предсказанно спавнит предмет и сразу кладёт его в руку вместо заменяемой сущности (или на пол при неудаче).
    /// </summary>
    /// <param name="proto">Прототип спавнимого предмета.</param>
    /// <param name="fallbackPosition">Координаты на карте, куда положить предмет, если он не попал в руки.</param>
    /// <param name="user">Пользователь, в руку которого нужно положить предмет.</param>
    /// <param name="replacedEntity">Заменяемая сущность в руке.</param>
    public void SpawnTrashReplacing(
        EntProtoId proto,
        MapCoordinates fallbackPosition,
        EntityUid? user,
        EntityUid? replacedEntity)
    {
        HandsComponent? handsComp = null;
        if (user != null && Resolve(user.Value, ref handsComp, false))
        {
            var spawnedTrash = EntityManager.PredictedSpawn(proto, TransformSystem.GetMapCoordinates(user.Value));
            if (CanPickupReplacing(user.Value, spawnedTrash, replacedEntity, handsComp: handsComp)
                && TryPickupReplacing(user.Value, spawnedTrash, replacedEntity, handsComp: handsComp))
            {
                return;
            }

            // Откат размещения: если положить в руку не удалось, переносим мусор в точку отката.
            TransformSystem.SetMapCoordinates(spawnedTrash, fallbackPosition);
            return;
        }

        EntityManager.PredictedSpawn(proto, fallbackPosition);
    }

    /// <summary>
    /// Спавнит результат переработки сразу в контейнер (если он указан и принимает сущность) или рядом с исходной сущностью.
    /// </summary>
    /// <param name="protoId">Прототип спавнимого предмета.</param>
    /// <param name="source">Исходная перерабатываемая сущность.</param>
    /// <param name="container">Целевой контейнер (например, слот руки), куда нужно сразу поместить предмет.</param>
    /// <returns>Идентификатор заспавненной сущности.</returns>
    public EntityUid SpawnInContainerOrNextTo(
        EntProtoId protoId,
        EntityUid source,
        BaseContainer? container)
    {
        if (container != null)
        {
            var spawned = EntityManager.PredictedSpawn(protoId, TransformSystem.GetMapCoordinates(container.Owner));
            SuppressClientPickupSound(spawned);

            // Если вставка не удалась, сущность остаётся на координатах владельца контейнера (откат в мир).
            ContainerSystem.Insert(spawned, container);
            return spawned;
        }

        return PredictedSpawnNextToOrDrop(protoId, source);
    }
}
