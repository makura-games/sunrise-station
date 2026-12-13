using System.Collections.Generic;
using Content.Shared.Hands.Components;
using Content.Shared.Item;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.Hands.EntitySystems;

public abstract partial class SharedHandsSystem
{
    [Dependency] private INetManager _net = default!;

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
            if (TryPickup(uid, newEntity, heldHand, checkActionBlocker, animateUser, animate, handsComp, item))
                return true;
        }

        return TryPickupAnyHand(uid, newEntity, checkActionBlocker, animateUser, animate, handsComp, item);
    }
    /// <summary>
    /// Проверяет, выполняется ли код на стороне клиента.
    /// </summary>
    /// <returns>Возвращает true на клиенте и false на сервере.</returns>
    public bool IsClientSide() => _net.IsClient;

    /// <summary>
    /// Спавнит предмет на сервере в Nullspace и сразу кладёт его в руку вместо заменяемой сущности, предотвращая обрыв звука при удалении предсказанной сущности.
    /// </summary>
    /// <param name="proto">Прототип спавнимого предмета.</param>
    /// <param name="fallbackPosition">Координаты на карте, куда положить предмет, если он не попал в руки.</param>
    /// <param name="user">Пользователь, в руку которого нужно положить предмет.</param>
    /// <param name="replacedEntity">Заменяемая сущность в руке.</param>
    /// <param name="shouldPickup">Нужно ли пытаться положить предмет в руку.</param>
    public void SpawnTrashReplacing(
        EntProtoId proto,
        MapCoordinates fallbackPosition,
        EntityUid? user,
        EntityUid? replacedEntity)
    {
        if (_net.IsClient)
            return;

        var spawnedTrash = Spawn(proto, MapCoordinates.Nullspace);

        if (user != null && TryPickupReplacing(user.Value, spawnedTrash, replacedEntity))
            return;

        TransformSystem.SetMapCoordinates(spawnedTrash, fallbackPosition);
    }

    /// <summary>
    /// Размещает список распакованных предметов по рукам: основной предмет в руку вместо упаковки, остальные — в свободные руки.
    /// </summary>
    /// <param name="uid">Идентификатор сущности с руками.</param>
    /// <param name="spawnedEntities">Список всех заспавненных из упаковки сущностей.</param>
    /// <param name="replacedEntity">Исходная упаковка, которая была в руке и удаляется.</param>
    public void PickupSpawnedItemsReplacing(
        EntityUid uid,
        IReadOnlyList<EntityUid> spawnedEntities,
        EntityUid? replacedEntity)
    {
        HandsComponent? handsComp = null;
        if (spawnedEntities.Count == 0 || !Resolve(uid, ref handsComp, false))
            return;

        var mainItem = spawnedEntities[^1];
        TryPickupReplacing(uid, mainItem, replacedEntity, handsComp: handsComp);

        for (var i = 0; i < spawnedEntities.Count - 1; i++)
        {
            TryPickupAnyHand(uid, spawnedEntities[i], handsComp: handsComp);
        }
    }
    /// <summary>
    /// Спавнит результат переработки сразу в контейнер (если он указан) или рядом с исходной сущностью, избегая звука падения на пол.
    /// </summary>
    /// <param name="protoId">Прототип спавнимого предмета.</param>
    /// <param name="source">Исходная перерабатываемая сущность.</param>
    /// <param name="container">Целевой контейнер (например, слот руки), куда нужно сразу поместить предмет.</param>
    /// <returns>Идентификатор заспавненной сущности.</returns>
    public EntityUid SpawnInContainerOrNextTo(
        EntProtoId protoId,
        EntityUid source,
        Robust.Shared.Containers.BaseContainer? container)
    {
        if (container != null)
        {
            var spawned = _net.IsServer
                ? Spawn(protoId, MapCoordinates.Nullspace)
                : EntityManager.PredictedSpawn(protoId, MapCoordinates.Nullspace);

            if (ContainerSystem.Insert(spawned, container))
                return spawned;

            TransformSystem.SetCoordinates(spawned, Transform(source).Coordinates);
            return spawned;
        }

        return PredictedSpawnNextToOrDrop(protoId, source);
    }
}
