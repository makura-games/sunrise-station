using System.Collections.Generic;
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
    /// <summary>
    /// Отвечает за замену удерживаемых в руках предметов и размещение результатов
    /// </summary>
    [Dependency] private INetManager _net = default!;

    /// <summary>
    /// Отключает звук автоподбора на клиенте у предсказанной сущности, чтобы избежать его обрыва при синхронизации с сервером.
    /// </summary>
    /// <param name="entity">Сущность, помещаемая в руку.</param>
    private void SuppressClientPickupSound(EntityUid entity)
    {
        if (_net.IsClient && TryComp<EmitSoundOnPickupComponent>(entity, out var pickupSound))
            pickupSound.Sound = null;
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
        if (!Resolve(uid, ref handsComp, false))
            return false;

        if (replacedEntity != null
            && IsHolding((uid, handsComp), replacedEntity.Value, out var heldHand)
            && ContainerSystem.TryGetContainer(uid, heldHand, out var handContainer)
            && ContainerSystem.Remove(replacedEntity.Value, handContainer, force: true))
        {
            SuppressClientPickupSound(newEntity);

            if (TryPickup(uid, newEntity, heldHand, checkActionBlocker, animateUser, animate: false, handsComp, item))
                return true;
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
        if (user != null)
        {
            var spawnedTrash = EntityManager.PredictedSpawn(proto, TransformSystem.GetMapCoordinates(user.Value));
            if (TryPickupReplacing(user.Value, spawnedTrash, replacedEntity))
                return;

            TransformSystem.SetMapCoordinates(spawnedTrash, fallbackPosition);
            return;
        }

        EntityManager.PredictedSpawn(proto, fallbackPosition);
    }

    /// <summary>
    /// Спавнит результат переработки сразу в контейнер (если он указан) или рядом с исходной сущностью.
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

            if (ContainerSystem.Insert(spawned, container))
                return spawned;

            return spawned;
        }

        return PredictedSpawnNextToOrDrop(protoId, source);
    }
}
