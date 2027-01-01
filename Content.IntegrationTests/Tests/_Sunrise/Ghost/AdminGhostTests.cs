#nullable enable
using System.Linq;
using Content.Client.Actions;
using Content.IntegrationTests.Fixtures;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Systems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._Sunrise.Ghost;
using Content.Shared.Access.Systems;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Solar;
using Content.Shared.Throwing;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Robust.Server.Console;
using Robust.Server.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Player;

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

        ICommonSession player = default!;
        await server.WaitAssertion(() => player = playerMan.Sessions.Single());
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

        var hasAdminData = false;
        await server.WaitPost(() =>
        {
            // Должность админа должна попасть в имя призрака (AGhostCommand.ApplyAdminTitle).
            var adminData = adminMan.GetAdminData(player);
            if (adminData == null)
                return;

            hasAdminData = true;
            var oldTitle = adminData.Title;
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
        NetEntity netGhost = default;
        EntityUid item = default;
        EntityUid uniform = default;
        EntityUid singleUserUi = default;

        await server.WaitPost(() =>
        {
            if (player.AttachedEntity is { } attached)
            {
                ghost = attached;
                netGhost = entMan.GetNetEntity(attached);
            }

            item = entMan.SpawnEntity("ClothingBackpack", testMap.GridCoords);
            uniform = entMan.SpawnEntity("ClothingUniformJumpsuitColorGrey", testMap.GridCoords);
            singleUserUi = entMan.SpawnEntity("ComputerAlert", testMap.GridCoords);
            // Без питания сервер запрещает прямое открытие интерфейса консоли.
            entMan.System<PowerReceiverSystem>().SetNeedsPower(singleUserUi, false);
            entMan.GetComponent<ApcPowerReceiverComponent>(singleUserUi).Powered = true;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(hasAdminData, Is.True);
            Assert.That(player.AttachedEntity, Is.Not.Null);

            // Имя агоста подписано должностью администратора и отражается в админском списке, а ID-карта сохраняет обычное имя.
            Assert.That(entMan.GetComponent<MetaDataComponent>(ghost).EntityName, Does.Contain(AdminTitle));
            var adminSystem = entMan.System<AdminSystem>();
            Assert.That(adminSystem.GetCachedPlayerInfo(player.UserId)?.CharacterName, Does.Contain(AdminTitle));
            var idCardSystem = entMan.System<SharedIdCardSystem>();
            Assert.That(idCardSystem.TryFindIdCard(ghost, out var idCard), Is.True);
            Assert.That(idCard.Comp.FullName, Does.Not.Contain(AdminTitle));

            var comp = entMan.GetComponent<InteractionRestrictionComponent>(ghost);

            // Запрет включён сразу, без дополнительных действий.
            Assert.That(comp.InteractionRestricted, Is.True);

            var actionUid = comp.InteractionToggleActionEntity;
            Assert.That(actionUid, Is.Not.Null);

            var action = entMan.GetComponent<ActionComponent>(actionUid!.Value);

            // Кнопка сразу отображается во включённом состоянии и задаёт кулдаун через useDelay.
            Assert.That(action.Toggled, Is.True);
            Assert.That(action.CheckCanInteract, Is.False);
            Assert.That(action.UseDelay, Is.EqualTo(TimeSpan.FromSeconds(3)));

            // Все кнопки консолей агоста должны сохранять ключевые слова/приоритет и отключать CheckCanInteract.
            var intrinsicUi = entMan.GetComponent<IntrinsicUIComponent>(ghost);
            foreach (var entry in intrinsicUi.UIs.Values)
            {
                Assert.That(entry.ToggleActionEntity, Is.Not.Null);
                var uiAction = entMan.GetComponent<ActionComponent>(entry.ToggleActionEntity!.Value);
                Assert.That(uiAction.CheckCanInteract, Is.False);
                Assert.That(uiAction.Priority, Is.LessThan(0));
                Assert.That(uiAction.Keywords, Does.Contain("console"));
            }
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

            var throwAttempt = new ThrowAttemptEvent(ghost, item);
            entMan.EventBus.RaiseLocalEvent(ghost, throwAttempt);
            Assert.That(throwAttempt.Cancelled, Is.True);

            // Под самозапретом агост не может случайно снять своё снаряжение на пол или надеть предмет в слот.
            var inventory = entMan.System<InventorySystem>();
            Assert.That(inventory.CanUnequip(ghost, "id", out _), Is.False);
            Assert.That(inventory.CanEquip(ghost, uniform, "jumpsuit", out _), Is.False);

            // Внешнюю singleUser-консоль нельзя занять при самозапрете, а собственный интерфейс — можно.
            var singleUserOpenAttempt = new UserOpenActivatableUIAttemptEvent(ghost, singleUserUi, silent: true);
            entMan.EventBus.RaiseLocalEvent(ghost, singleUserOpenAttempt);
            Assert.That(singleUserOpenAttempt.Cancelled, Is.True);

            var selfOpenAttempt = new UserOpenActivatableUIAttemptEvent(ghost, ghost, silent: true);
            entMan.EventBus.RaiseLocalEvent(ghost, selfOpenAttempt);
            Assert.That(selfOpenAttempt.Cancelled, Is.False);

            // Под самозапретом агост не должен получать верб открытия чужого хранилища (рюкзака/ящика).
            var openStorageText = Loc.GetString("comp-storage-verb-open-storage");
            var verbSystem = entMan.System<SharedVerbSystem>();
            var restrictedVerbs = verbSystem.GetLocalVerbs(item, ghost, typeof(ActivationVerb));
            Assert.That(restrictedVerbs.Any(v => v.Text == openStorageText), Is.False);
        });

        // Нажатие через клиентский запрос действия (RequestPerformActionEvent) переключает состояние сразу
        // и запускает кулдаун (useDelay) с полной проверкой ActionValidateEvent.
        var client = pair.Client;

        await client.WaitPost(() =>
        {
            var clientEntMan = client.EntMan;
            var clientGhost = clientEntMan.GetEntity(netGhost);
            var comp = clientEntMan.GetComponent<InteractionRestrictionComponent>(clientGhost);
            var actionUid = comp.InteractionToggleActionEntity!.Value;
            var action = new Entity<ActionComponent>(actionUid, clientEntMan.GetComponent<ActionComponent>(actionUid));

            clientEntMan.System<ActionsSystem>().TriggerAction(action);
        });

        await pair.RunUntilSynced();

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<InteractionRestrictionComponent>(ghost);
            var actionUid = comp.InteractionToggleActionEntity!.Value;

            // Состояние изменилось сразу, без задержки.
            Assert.That(comp.InteractionRestricted, Is.False);

            // Кнопка ушла в кулдаун на несколько секунд после нажатия.
            Assert.That(entMan.GetComponent<ActionComponent>(actionUid).Cooldown, Is.Not.Null);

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

            var throwAllowed = new ThrowAttemptEvent(ghost, item);
            entMan.EventBus.RaiseLocalEvent(ghost, throwAllowed);
            Assert.That(throwAllowed.Cancelled, Is.False);

            var inventory = entMan.System<InventorySystem>();
            Assert.That(inventory.CanUnequip(ghost, "id", out _), Is.True);
            Assert.That(inventory.CanEquip(ghost, uniform, "jumpsuit", out _), Is.True);

            var singleUserOpenAllowed = new UserOpenActivatableUIAttemptEvent(ghost, singleUserUi, silent: true);
            entMan.EventBus.RaiseLocalEvent(ghost, singleUserOpenAllowed);
            Assert.That(singleUserOpenAllowed.Cancelled, Is.False);

            // После снятия самозапрета верб открытия хранилища появляется снова.
            var openStorageText = Loc.GetString("comp-storage-verb-open-storage");
            var verbSystem = entMan.System<SharedVerbSystem>();
            var allowedVerbs = verbSystem.GetLocalVerbs(item, ghost, typeof(ActivationVerb));
            Assert.That(allowedVerbs.Any(v => v.Text == openStorageText), Is.True);
        });

        // Повторное нажатие через клиентский запрос во время кулдауна должно отклоняться TryPerformAction.
        await client.WaitPost(() =>
        {
            var clientEntMan = client.EntMan;
            var clientGhost = clientEntMan.GetEntity(netGhost);
            var comp = clientEntMan.GetComponent<InteractionRestrictionComponent>(clientGhost);
            var actionUid = comp.InteractionToggleActionEntity!.Value;
            var action = new Entity<ActionComponent>(actionUid, clientEntMan.GetComponent<ActionComponent>(actionUid));

            clientEntMan.System<ActionsSystem>().TriggerAction(action);
        });

        await pair.RunUntilSynced();

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<InteractionRestrictionComponent>(ghost);
            var actionUid = comp.InteractionToggleActionEntity!.Value;
            var action = entMan.GetComponent<ActionComponent>(actionUid);

            Assert.That(entMan.System<SharedActionsSystem>().IsCooldownActive(action), Is.True);
            Assert.That(comp.InteractionRestricted, Is.False);
        });

        EntityUid crate = default;
        var pullStarted = false;
        var externalUiOpened = false;
        var selfUiOpened = false;
        await server.WaitPost(() =>
        {
            var pullingSystem = entMan.System<PullingSystem>();
            var uiSystem = entMan.System<SharedUserInterfaceSystem>();
            var activatableUiSystem = entMan.System<ActivatableUISystem>();
            var aui = entMan.GetComponent<ActivatableUIComponent>(singleUserUi);

            crate = entMan.SpawnEntity("CrateGenericSteel", testMap.GridCoords);
            pullStarted = pullingSystem.TryStartPull(ghost, crate);

            activatableUiSystem.SetCurrentSingleUser(singleUserUi, ghost, aui);
            externalUiOpened = uiSystem.TryOpenUi(singleUserUi, aui.Key!, ghost);
            selfUiOpened = uiSystem.TryOpenUi(ghost, SolarControlConsoleUiKey.Key, ghost);
        });

        await server.WaitAssertion(() =>
        {
            var aui = entMan.GetComponent<ActivatableUIComponent>(singleUserUi);
            Assert.That(pullStarted, Is.True);
            Assert.That(entMan.GetComponent<PullerComponent>(ghost).Pulling, Is.EqualTo(crate));
            Assert.That(externalUiOpened, Is.True);
            Assert.That(aui.CurrentSingleUser, Is.EqualTo(ghost));
            Assert.That(selfUiOpened, Is.True);
        });

        var reRestricted = false;
        await server.WaitPost(() =>
        {
            var restrictionSystem = entMan.System<InteractionRestrictionSystem>();
            var comp = entMan.GetComponent<InteractionRestrictionComponent>(ghost);
            reRestricted = restrictionSystem.TrySetInteractionRestricted((ghost, comp), true);
        });

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<InteractionRestrictionComponent>(ghost);
            var uiSystem = entMan.System<SharedUserInterfaceSystem>();
            var aui = entMan.GetComponent<ActivatableUIComponent>(singleUserUi);
            Assert.That(reRestricted, Is.True);
            Assert.That(comp.InteractionRestricted, Is.True);
            Assert.That(entMan.GetComponent<PullerComponent>(ghost).Pulling, Is.Null);
            // При повторном включении самозапрета внешняя singleUser-консоль освобождается, а собственный BUI остаётся открыт.
            Assert.That(uiSystem.IsUiOpen(singleUserUi, aui.Key!, ghost), Is.False);
            Assert.That(aui.CurrentSingleUser, Is.Null);
            Assert.That(uiSystem.IsUiOpen(ghost, SolarControlConsoleUiKey.Key, ghost), Is.True);
        });
    }
}
