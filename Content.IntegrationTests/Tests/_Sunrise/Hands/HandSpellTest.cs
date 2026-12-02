using System.Linq;
using Content.Shared._Sunrise.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Hands;

[TestFixture]
public sealed class HandSpellTest
{
    private const string SpellPrototype = "SunriseTestHandSpell";

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: SunriseTestHandSpell
          parent: BaseItem
          components:
          - type: Sprite
            sprite: Objects/Tools/crowbar.rsi
            state: icon
          - type: HandSpell
        """;

    [TestCase(false)]
    [TestCase(true)]
    public async Task TwoClientsNeverReceiveSpellOutsideOriginalHand(bool transfer)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await using var observerPair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var observer = observerPair.Client;
        var server = pair.Server;
        var em = server.EntMan;
        await observer.Connect(server);
        await Sync(30);
        var map = await pair.CreateTestMap();
        EntityUid user = default, spell = default;
        NetEntity userNet = default, spellNet = default;
        await server.WaitPost(() =>
        {
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            var otherSession = server.PlayerMan.Sessions.Single(s => s != pair.Player);
            var watcher = em.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(otherSession, watcher);
            server.System<HandSpellSystem>().TryToggleHandSpell(user, SpellPrototype);
            spell = server.System<SharedHandsSystem>().EnumerateHeld(user).Single();
            userNet = em.GetNetEntity(user);
            spellNet = em.GetNetEntity(spell);
        });
        await Sync(15);
        await pair.Client.WaitAssertion(() => Assert.That(pair.Client.EntMan.TryGetEntity(spellNet, out _), Is.True));
        await server.WaitPost(() =>
        {
            var hands = server.System<SharedHandsSystem>();
            if (transfer)
            {
                var bag = em.SpawnEntity(null, map.GridCoords);
                var slot = server.System<SharedContainerSystem>().EnsureContainer<ContainerSlot>(bag, "observer-test");
                hands.TryDropIntoContainer(user, spell, slot);
            }
            else
                hands.TryDrop(user, spell);
        });
        for (var i = 0; i < 10; i++)
        {
            await Sync(1);
            await pair.Client.WaitAssertion(() => CheckClient(pair.Client.EntMan));
            await observer.WaitAssertion(() => CheckClient(observer.EntMan));
        }

        await server.WaitAssertion(() => Assert.That(em.Deleted(spell), Is.True));
        await observer.WaitPost(() =>
            ((IClientNetManager)observer.NetMan).ClientDisconnect("Hand spell test complete"));
        await Sync(5);
        await observerPair.CleanReturnAsync();
        await pair.CleanReturnAsync();

        async Task Sync(int ticks)
        {
            await Task.WhenAll(pair.RunTicksSync(ticks), observer.WaitRunTicks(ticks));
        }

        void CheckClient(IEntityManager clientEntities)
        {
            if (!clientEntities.TryGetEntity(spellNet, out var clientSpell) ||
                !clientEntities.EntityExists(clientSpell.Value))
                return;
            var xform = clientEntities.GetComponent<TransformComponent>(clientSpell.Value);
            if (xform.MapID == MapId.Nullspace)
                return;
            Assert.That(clientEntities.TryGetEntity(userNet, out var holder), Is.True);
            Assert.That(xform.ParentUid, Is.EqualTo(holder!.Value));
            Assert.That(clientEntities.GetComponent<MetaDataComponent>(clientSpell.Value)
                    .Flags.HasFlag(MetaDataFlags.InContainer),
                Is.True);
        }
    }

    [TestCase("drop", TestName = "DropDoesNotReachObserver")]
    [TestCase("container", TestName = "ContainerTransferCannotPreserveSpell")]
    [TestCase("force")]
    [TestCase("death")]
    [TestCase("delete")]
    [TestCase("hand")]
    public async Task LeavingHandDispelsImmediately(string operation)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid user = default, spell = default;
        NetEntity spellNet = default;
        bool usableAfterRemoval = true;
        bool pureProbePreservedSpell = false;
        bool handTransferCancelled = true;
        await server.WaitPost(() =>
        {
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            var observer = em.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, observer);
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            var handSpells = server.System<HandSpellSystem>();
            handSpells.TryToggleHandSpell(user, SpellPrototype);
            spell = server.System<SharedHandsSystem>().EnumerateHeld(user).Single();
            spellNet = em.GetNetEntity(spell);
            var hands = server.System<SharedHandsSystem>();
            // Пробная проверка не имеет побочных эффектов.
            hands.CanDrop(user, spell);
            pureProbePreservedSpell = !em.GetComponent<HandSpellComponent>(spell).Dispelled;
            if (operation == "hand")
            {
                hands.IsHolding(user, spell, out var initialHand);
                hands.SwapHands(user);
                pureProbePreservedSpell &= !em.GetComponent<HandSpellComponent>(spell).Dispelled;
                handTransferCancelled = !hands.TryMoveHeldEntityToActiveHand(user, initialHand);
            }
            else if (operation == "container")
            {
                var bag = em.SpawnEntity(null, map.GridCoords);
                var slot = server.System<SharedContainerSystem>().EnsureContainer<ContainerSlot>(bag, "test-slot");
                hands.TryDropIntoContainer(user, spell, slot);
            }
            else if (operation == "force")
            {
                var containers = server.System<SharedContainerSystem>();
                containers.TryGetContainingContainer(spell, out var container);
                containers.Remove(spell, container!, force: true);
            }
            else if (operation == "death")
                server.System<MobStateSystem>().ChangeMobState(user, Content.Shared.Mobs.MobState.Dead);
            else if (operation == "delete")
                em.DeleteEntity(user);
            else
                hands.TryDrop(user, spell);

            usableAfterRemoval = handSpells.IsActive(spell);
        });
        await server.WaitAssertion(() => Assert.That(usableAfterRemoval,
            Is.False,
            "Заклинание должно стать недействующим ещё до удаления в конце тика."));
        Assert.That(pureProbePreservedSpell, Is.True);
        Assert.That(handTransferCancelled, Is.True);
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() => Assert.That(em.Deleted(spell), Is.True));
        await pair.Client.WaitAssertion(() =>
        {
            if (pair.Client.EntMan.TryGetEntity(spellNet, out var received))
                Assert.That(pair.Client.EntMan.GetComponent<TransformComponent>(received.Value).MapID,
                    Is.EqualTo(MapId.Nullspace));
        });
        await pair.CleanReturnAsync();
    }
}
