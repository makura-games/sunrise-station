#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Administration.Managers;
using Content.Shared._Sunrise.Ghost;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.UserInterface;
using Robust.Server.Console;
using Robust.Server.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.Ghost;

[TestFixture]
public sealed class AdminGhostTests : GameTest
{
    /// <summary>
    /// Должность администратора, которой подписывается имя агоста в тесте.
    /// </summary>
    private const string AdminTitle = "Тестовый админ";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true
    };

    /// <summary>
    /// Самозапрет на взаимодействие должен быть включён сразу при входе в агоста,
    /// переключение кнопки — без задержки, но с кулдауном на кнопке, а имя агоста подписано должностью.
    /// </summary>
    [Test]
    public async Task AghostInteractionRestrictedByDefault()
    {
        var pair = Pair;
        var server = pair.Server;

        var entMan = server.EntMan;
        var playerMan = server.ResolveDependency<IPlayerManager>();
        var serverConsole = server.ResolveDependency<IServerConsoleHost>();
        var adminMan = server.ResolveDependency<IAdminManager>();

        var player = playerMan.Sessions.Single();
        var testMap = await pair.CreateTestMap();

        // У игрока должно быть сознание и тело, иначе команда aghost не сработает.
        await server.WaitPost(() =>
        {
            var mindSystem = entMan.System<SharedMindSystem>();

            var body = entMan.SpawnEntity(null, testMap.GridCoords);
            entMan.EnsureComponent<MindContainerComponent>(body);

            var mind = mindSystem.CreateMind(player.UserId, "Aghost Tester");
            mindSystem.TransferTo(mind, body, mind: mind);
        });

        await pair.RunUntilSynced();

        await server.WaitAssertion(() =>
        {
            // Должность админа должна попасть в имя призрака (AGhostCommand.ApplyAdminTitle).
            var adminData = adminMan.GetAdminData(player);
            Assert.That(adminData, Is.Not.Null);

            var oldTitle = adminData!.Title;
            try
            {
                adminData.Title = AdminTitle;
                serverConsole.ExecuteCommand(player, "aghost");
            }
            finally
            {
                adminData.Title = oldTitle;
            }
        });

        await pair.RunUntilSynced();

        EntityUid ghost = default;
        EntityUid item = default;
        EntityUid singleUserUi = default;

        await server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.Not.Null);
            ghost = player.AttachedEntity!.Value;
            item = entMan.SpawnEntity("ClothingBackpack", MapCoordinates.Nullspace);
            singleUserUi = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
            entMan.AddComponent<ActivatableUIComponent>(singleUserUi).SingleUser = true;

            // Имя агоста подписано должностью администратора.
            Assert.That(entMan.GetComponent<MetaDataComponent>(ghost).EntityName, Does.Contain(AdminTitle));

            var comp = entMan.GetComponent<InteractionRestrictionComponent>(ghost);

            // Запрет включён сразу, без дополнительных действий.
            Assert.That(comp.InteractionRestricted, Is.True);

            var actionUid = comp.InteractionToggleActionEntity;
            Assert.That(actionUid, Is.Not.Null);

            var action = entMan.GetComponent<ActionComponent>(actionUid!.Value);

            // Кнопка сразу отображается во включённом состоянии.
            Assert.That(action.Toggled, Is.True);

            // Кнопка должна работать даже при включённом запрете, иначе его нельзя снять.
            Assert.That(action.CheckCanInteract, Is.False);
        });

        await server.WaitAssertion(() =>
        {
            // Общее взаимодействие без цели (например, строительство) при самозапрете должно блокироваться.
            var noTargetAttempt = new InteractionAttemptEvent(ghost, null);
            entMan.EventBus.RaiseLocalEvent(ghost, ref noTargetAttempt);
            Assert.That(noTargetAttempt.Cancelled, Is.True);

            // Собственные интерфейсы (BUI) должны открываться: цель совпадает с самим агостом.
            var selfAttempt = new InteractionAttemptEvent(ghost, ghost);
            entMan.EventBus.RaiseLocalEvent(ghost, ref selfAttempt);
            Assert.That(selfAttempt.Cancelled, Is.False);

            // А вот взаимодействие с объектами мира — должно блокироваться.
            var worldAttempt = new InteractionAttemptEvent(ghost, item);
            entMan.EventBus.RaiseLocalEvent(ghost, ref worldAttempt);
            Assert.That(worldAttempt.Cancelled, Is.True);

            // Остальные попытки взаимодействия и атаки тоже должны отменяться при включённом запрете.
            var useAttempt = new UseAttemptEvent(ghost, item);
            entMan.EventBus.RaiseLocalEvent(ghost, useAttempt);
            Assert.That(useAttempt.Cancelled, Is.True);

            var pickupAttempt = new PickupAttemptEvent(ghost, item, true);
            entMan.EventBus.RaiseLocalEvent(ghost, pickupAttempt);
            Assert.That(pickupAttempt.Cancelled, Is.True);

            var dropAttempt = new DropAttemptEvent();
            entMan.EventBus.RaiseLocalEvent(ghost, dropAttempt);
            Assert.That(dropAttempt.Cancelled, Is.True);

            var attackAttempt = new AttackAttemptEvent(ghost);
            entMan.EventBus.RaiseLocalEvent(ghost, attackAttempt);
            Assert.That(attackAttempt.Cancelled, Is.True);

            // Внешнюю singleUser-консоль нельзя занять при самозапрете, а собственный интерфейс — можно.
            var singleUserOpenAttempt = new UserOpenActivatableUIAttemptEvent(ghost, singleUserUi, silent: true);
            entMan.EventBus.RaiseLocalEvent(ghost, singleUserOpenAttempt);
            Assert.That(singleUserOpenAttempt.Cancelled, Is.True);

            var selfOpenAttempt = new UserOpenActivatableUIAttemptEvent(ghost, ghost, silent: true);
            entMan.EventBus.RaiseLocalEvent(ghost, selfOpenAttempt);
            Assert.That(selfOpenAttempt.Cancelled, Is.False);
        });

        // Нажатие переключает состояние сразу, но кнопка уходит в кулдаун.
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<InteractionRestrictionComponent>(ghost);
            var actionUid = comp.InteractionToggleActionEntity!.Value;
            var action = new Entity<ActionComponent>(actionUid, entMan.GetComponent<ActionComponent>(actionUid));
            var performer = new Entity<ActionsComponent?>(ghost, entMan.GetComponent<ActionsComponent>(ghost));

            entMan.System<SharedActionsSystem>().PerformAction(performer, action);

            // Состояние изменилось сразу, без задержки.
            Assert.That(comp.InteractionRestricted, Is.False);

            // Кнопка ушла в кулдаун на несколько секунд после нажатия.
            Assert.That(entMan.GetComponent<ActionComponent>(actionUid).Cooldown, Is.Not.Null);
        });

        await server.WaitAssertion(() =>
        {
            // После снятия запрета те же события больше не должны отменяться.
            var interactionAttempt = new InteractionAttemptEvent(ghost, item);
            entMan.EventBus.RaiseLocalEvent(ghost, ref interactionAttempt);
            Assert.That(interactionAttempt.Cancelled, Is.False);

            var noTargetAttempt = new InteractionAttemptEvent(ghost, null);
            entMan.EventBus.RaiseLocalEvent(ghost, ref noTargetAttempt);
            Assert.That(noTargetAttempt.Cancelled, Is.False);

            var useAttempt = new UseAttemptEvent(ghost, item);
            entMan.EventBus.RaiseLocalEvent(ghost, useAttempt);
            Assert.That(useAttempt.Cancelled, Is.False);

            var pickupAttempt = new PickupAttemptEvent(ghost, item, true);
            entMan.EventBus.RaiseLocalEvent(ghost, pickupAttempt);
            Assert.That(pickupAttempt.Cancelled, Is.False);

            var dropAttempt = new DropAttemptEvent();
            entMan.EventBus.RaiseLocalEvent(ghost, dropAttempt);
            Assert.That(dropAttempt.Cancelled, Is.False);

            var attackAllowed = new AttackAttemptEvent(ghost);
            entMan.EventBus.RaiseLocalEvent(ghost, attackAllowed);
            Assert.That(attackAllowed.Cancelled, Is.False);

            var singleUserOpenAllowed = new UserOpenActivatableUIAttemptEvent(ghost, singleUserUi, silent: true);
            entMan.EventBus.RaiseLocalEvent(ghost, singleUserOpenAllowed);
            Assert.That(singleUserOpenAllowed.Cancelled, Is.False);

            // При выключенном самозапрете можно начать перетаскивание, а его включение должно остановить тягу.
            var pullingSystem = entMan.System<PullingSystem>();
            var crate = entMan.SpawnEntity("CrateGenericSteel", testMap.GridCoords);
            Assert.That(pullingSystem.TryStartPull(ghost, crate), Is.True);
            Assert.That(entMan.GetComponent<PullerComponent>(ghost).Pulling, Is.EqualTo(crate));

            var restrictionSystem = entMan.System<InteractionRestrictionSystem>();
            var comp = entMan.GetComponent<InteractionRestrictionComponent>(ghost);
            Assert.That(restrictionSystem.TrySetInteractionRestricted((ghost, comp), true), Is.True);
            Assert.That(comp.InteractionRestricted, Is.True);
            Assert.That(entMan.GetComponent<PullerComponent>(ghost).Pulling, Is.Null);
        });
    }
}
