using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using System.Collections.Generic;
using Content.Server._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.RadialSelector;
using Content.Shared.Actions;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkMidasTouchTest
{
    private static readonly EntProtoId MidasActionProtoId = "ActionClockworkMidasTouch";

    [Test]
    public async Task MidasConversionAndBrassChoiceTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var stackSys = server.System<SharedStackSystem>();
        var uiSys = server.System<UserInterfaceSystem>();
        var actionsSys = server.System<SharedActionsSystem>();
        var handsSys = server.System<SharedHandsSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        await server.WaitAssertion(() =>
        {
            var cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            // 0. Подготовленный экшен: переключение ауры в руке не удаляет экшен, пока заклинание не применено.
            var midasAction = actionsSys.AddAction(cultist, MidasActionProtoId);
            Assert.That(midasAction, Is.Not.Null);

            var toggleOn = new ClockworkMidasTouchActionEvent { Performer = cultist, Action = (midasAction!.Value, null!) };
            entMan.EventBus.RaiseLocalEvent(cultist, toggleOn);
            Assert.That(toggleOn.Handled, Is.True);

            EntityUid? spawnedAura = null;
            foreach (var held in handsSys.EnumerateHeld(cultist))
            {
                if (entMan.HasComponent<SunriseTouchSpellMidasComponent>(held))
                    spawnedAura = held;
            }
            Assert.That(spawnedAura, Is.Not.Null);

            // Повторный клик убирает ауру, но оставляет подготовленный экшен.
            var toggleOff = new ClockworkMidasTouchActionEvent { Performer = cultist, Action = (midasAction.Value, null!) };
            entMan.EventBus.RaiseLocalEvent(cultist, toggleOff);
            Assert.That(entMan.IsQueuedForDeletion(spawnedAura!.Value), Is.True);
            Assert.That(entMan.Deleted(midasAction.Value), Is.False);
            entMan.DeleteEntity(spawnedAura.Value);

            // Снова вызываем ауру из экшена и применяем на сталь 5:1 -> экшен тратится!
            var toggleAgain = new ClockworkMidasTouchActionEvent { Performer = cultist, Action = (midasAction.Value, null!) };
            entMan.EventBus.RaiseLocalEvent(cultist, toggleAgain);
            EntityUid midas1 = default;
            foreach (var held in handsSys.EnumerateHeld(cultist))
            {
                if (entMan.HasComponent<SunriseTouchSpellMidasComponent>(held))
                    midas1 = held;
            }
            Assert.That(midas1.IsValid(), Is.True);

            // 1. Конверсия стали 5:1 (12 листов стали -> 2 листа латуни, 2 листа стали остаётся, экшен потрачен).
            var steel = entMan.SpawnEntity("SheetSteel1", coords);
            var steelStack = entMan.GetComponent<StackComponent>(steel);
            stackSys.SetCount((steel, steelStack), 12);

            Assert.That(enchantSys.TryApplyMidasTouch(midas1, steel, cultist), Is.True);
            Assert.That(steelStack.Count, Is.EqualTo(2));
            Assert.That(entMan.IsQueuedForDeletion(midas1), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(midasAction.Value) || entMan.Deleted(midasAction.Value), Is.True);

            var brassAfterSteel = CountAndClearBrass(entMan);
            Assert.That(brassAfterSteel, Is.EqualTo(2));
            entMan.DeleteEntity(midas1);

            // 2. Конверсия пластали 1:1 (3 листа пластали -> 3 листа латуни).
            var plasteel = entMan.SpawnEntity("SheetPlasteel1", coords);
            var plasteelStack = entMan.GetComponent<StackComponent>(plasteel);
            stackSys.SetCount((plasteel, plasteelStack), 3);

            var midas2 = entMan.SpawnEntity("SunriseTouchSpellMidas", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, midas2), Is.True);
            Assert.That(enchantSys.TryApplyMidasTouch(midas2, plasteel, cultist), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(midas2), Is.True);

            var brassAfterPlasteel = CountAndClearBrass(entMan);
            Assert.That(brassAfterPlasteel, Is.EqualTo(3));
            entMan.DeleteEntity(midas2);

            // 3. Выбор по латуни: закрытие UI без выбора НЕ должно списывать лист латуни.
            var brass = entMan.SpawnEntity("SheetBrass1", coords);
            var brassStack = entMan.GetComponent<StackComponent>(brass);
            stackSys.SetCount((brass, brassStack), 2);

            var midas3 = entMan.SpawnEntity("SunriseTouchSpellMidas", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, midas3), Is.True);
            var midas3Comp = entMan.GetComponent<SunriseTouchSpellMidasComponent>(midas3);
            Assert.That(enchantSys.TryApplyMidasTouch((midas3, midas3Comp), brass, cultist), Is.True);

            // Лист ещё не списан, аура не удалена.
            Assert.That(brassStack.Count, Is.EqualTo(2));
            Assert.That(midas3Comp.PendingBrassTarget, Is.EqualTo(brass));
            Assert.That(entMan.IsQueuedForDeletion(midas3), Is.False);

            // Закрываем UI без выбора -> латунь не потеряна.
            uiSys.CloseUi(midas3, ClockworkMagicUiKey.MidasChoice, cultist);
            Assert.That(brassStack.Count, Is.EqualTo(2));
            Assert.That(entMan.IsQueuedForDeletion(midas3), Is.False);

            // 4. Подтверждённый выбор "cog" списывает ровно 1 лист латуни, спавнит SunriseIntegrationCog и удаляет ауру.
            Assert.That(enchantSys.TryApplyMidasTouch((midas3, midas3Comp), brass, cultist), Is.True);
            var selectMsg = new RadialSelectorSelectedMessage("cog")
            {
                Actor = cultist,
                UiKey = ClockworkMagicUiKey.MidasChoice,
            };
            entMan.EventBus.RaiseLocalEvent(midas3, selectMsg);

            Assert.That(brassStack.Count, Is.EqualTo(1));
            Assert.That(entMan.IsQueuedForDeletion(midas3), Is.True);

            var cogCount = 0;
            var cogQuery = entMan.EntityQueryEnumerator<IntegrationCogItemComponent>();
            while (cogQuery.MoveNext(out _, out _))
            {
                cogCount++;
            }

            Assert.That(cogCount, Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    private static int CountAndClearBrass(IEntityManager entMan)
    {
        var total = 0;
        var toDelete = new List<EntityUid>();
        var query = entMan.EntityQueryEnumerator<StackComponent>();
        while (query.MoveNext(out var uid, out var stack))
        {
            if (entMan.IsQueuedForDeletion(uid))
                continue;

            if (stack.StackTypeId == "Brass")
            {
                total += stack.Count;
                toDelete.Add(uid);
            }
        }

        foreach (var uid in toDelete)
            entMan.DeleteEntity(uid);

        return total;
    }
}
