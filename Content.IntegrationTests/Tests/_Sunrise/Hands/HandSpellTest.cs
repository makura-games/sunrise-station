using System.Linq;
using Content.Shared._Sunrise.BloodCult.Components;
using Content.Shared._Sunrise.BloodCult.Items;
using Content.Shared._Sunrise.Hands;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;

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

    [Test]
    public async Task BarrageSurvivesOnlyShotTransfer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid barrage = default;
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var hands = server.System<SharedHandsSystem>();
            var spells = server.System<HandSpellSystem>();
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(spells.TryToggleHandSpell(user, "BloodBoltBarrage"), Is.True);
            barrage = hands.EnumerateHeld(user).Single();
            Assert.That(hands.TryGetEmptyHand(user, out var other), Is.True);

            var attempt = new ShotAttemptedEvent { User = user, Used = (barrage, em.GetComponent<GunComponent>(barrage)) };
            em.EventBus.RaiseLocalEvent(barrage, ref attempt);
            Assert.That(attempt.Cancelled, Is.False);
            var shot = new GunShotEvent(user, []);
            em.EventBus.RaiseLocalEvent(barrage, ref shot);
            Assert.That(hands.GetActiveHand(user), Is.EqualTo(other));
            Assert.That(hands.GetActiveItem(user), Is.EqualTo(barrage));
            Assert.That(spells.IsActive(barrage), Is.True);

            var containers = server.System<SharedContainerSystem>();
            var bag = em.SpawnEntity(null, map.GridCoords);
            var slot = containers.EnsureContainer<ContainerSlot>(bag, "test-slot");
            Assert.That(containers.Insert(barrage, slot), Is.True);
            Assert.That(em.IsQueuedForDeletion(barrage), Is.True);
            Assert.That(spells.IsActive(barrage), Is.False);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() => Assert.That(server.EntMan.Deleted(barrage), Is.True));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReplaceBarrageWithBothHandsFull()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var hands = server.System<SharedHandsSystem>();
            var spells = server.System<HandSpellSystem>();
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(spells.TryToggleHandSpell(user, "BloodBoltBarrage"), Is.True);
            var barrage = hands.EnumerateHeld(user).Single();
            var tool = em.SpawnEntity("Crowbar", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, tool), Is.True);
            Assert.That(hands.GetActiveItem(user), Is.EqualTo(barrage));

            Assert.That(spells.TryToggleHandSpell(user, "CultBloodSpell", dropHeldItem: true), Is.True);
            Assert.That(em.IsQueuedForDeletion(barrage), Is.True);
            Assert.That(hands.IsHolding(user, tool), Is.True);
            Assert.That(em.HasComponent<CultBloodSpellComponent>(hands.GetActiveItem(user)), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BlockingDispelsHeldSpellsAndPreventsPickup()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var hands = server.System<SharedHandsSystem>();
            var spells = server.System<HandSpellSystem>();
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(spells.TryToggleHandSpell(user, "BloodBoltBarrage"), Is.True);
            var barrage = hands.EnumerateHeld(user).Single();
            Assert.That(spells.TryToggleHandSpell(user, SpellPrototype), Is.True);
            em.AddComponent<BlockHandSpellComponent>(user);
            Assert.That(hands.EnumerateHeld(user), Is.Empty);
            Assert.That(em.IsQueuedForDeletion(barrage), Is.True);
            var attempt = new ShotAttemptedEvent { User = user, Used = (barrage, em.GetComponent<GunComponent>(barrage)) };
            em.EventBus.RaiseLocalEvent(barrage, ref attempt);
            Assert.That(attempt.Cancelled, Is.True);
            Assert.That(spells.TryToggleHandSpell(user, SpellPrototype), Is.False);
            var spell = em.SpawnEntity(SpellPrototype, map.GridCoords);
            Assert.That(hands.TryPickup(user, spell), Is.False);
            Assert.That(hands.TryPickup(user, em.SpawnEntity("Crowbar", map.GridCoords)), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(24, 200)]
    [TestCase(12, 100)]
    [TestCase(0, 0)]
    public async Task BarrageRefundMatchesRemainingShots(int remaining, int expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var hands = server.System<SharedHandsSystem>();
            var spells = server.System<HandSpellSystem>();
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            var cultist = em.AddComponent<BloodCultistComponent>(user);
            Assert.That(spells.TryToggleHandSpell(user, "CultBloodSpell"), Is.True);
            var spell = hands.EnumerateHeld(user).Single();
            cultist.BloodCharges = em.GetComponent<CultBloodSpellComponent>(spell).BloodBoltBarrageCost;

            em.EventBus.RaiseLocalEvent(spell, new CultBloodSpellCreateBloodBoltBarrageBuiMessage { Actor = user });
            var barrage = hands.EnumerateHeld(user).Single();
            Assert.That(em.GetComponent<MetaDataComponent>(barrage).EntityPrototype?.ID, Is.EqualTo("BloodBoltBarrage"));
            Assert.That(cultist.BloodCharges == 0, Is.True);
            em.GetComponent<BasicEntityAmmoProviderComponent>(barrage).Count = remaining;
            hands.TryDrop(user, barrage);
            Assert.That(spells.TryDispel(barrage), Is.False);
            Assert.That(cultist.BloodCharges, Is.EqualTo((FixedPoint2) expected));
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task TwoClientsNeverReceiveSpellOutsideOriginalHand(bool transfer)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await using var observerPair = await PoolManager.GetServerClient(new PoolSettings { Destructive = true });
        var observer = observerPair.Client;
        var server = pair.Server;
        var em = server.EntMan;
        await observer.Connect(server);
        // Ждём завершения начальной сетевой синхронизации второго клиента.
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
        // Ждём репликации заклинания на подключённые клиенты.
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
            {
                hands.TryDrop(user, spell);
            }
        });

        for (var i = 0; i < 10; i++)
        {
            await Sync(1);
            await pair.Client.WaitAssertion(() => CheckClient(pair.Client.EntMan));
            await observer.WaitAssertion(() => CheckClient(observer.EntMan));
        }

        await server.WaitAssertion(() => Assert.That(em.Deleted(spell), Is.True));
        await observer.WaitPost(() =>
            ((IClientNetManager) observer.NetMan).ClientDisconnect("Hand spell test complete"));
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

    [Test]
    public async Task CanDropAndSwapHandsDoNotDispelSpell()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var hands = server.System<SharedHandsSystem>();
        var handSpells = server.System<HandSpellSystem>();
        var map = await pair.CreateTestMap();
        EntityUid user = default, spell = default;
        var canDropDispelled = true;
        var swapDispelled = true;

        await server.WaitPost(() =>
        {
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            handSpells.TryToggleHandSpell(user, SpellPrototype);
            spell = hands.EnumerateHeld(user).Single();

            hands.CanDrop(user, spell);
            canDropDispelled = em.GetComponent<HandSpellComponent>(spell).Dispelled;

            hands.SwapHands(user);
            swapDispelled = em.GetComponent<HandSpellComponent>(spell).Dispelled;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(canDropDispelled, Is.False);
            Assert.That(swapDispelled, Is.False);
            Assert.That(handSpells.IsActive(spell), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("drop", TestName = "DropDoesNotReachObserver")]
    [TestCase("container", TestName = "ContainerTransferCannotPreserveSpell")]
    [TestCase("force")]
    [TestCase("death")]
    [TestCase("delete")]
    [TestCase("hand")]
    public async Task LeavingHandDispelsImmediately(string operation)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var hands = server.System<SharedHandsSystem>();
        var handSpells = server.System<HandSpellSystem>();
        var map = await pair.CreateTestMap();
        EntityUid user = default, spell = default;
        NetEntity spellNet = default;
        var usableAfterRemoval = true;
        var handTransferSucceeded = false;

        await server.WaitPost(() =>
        {
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            var observer = em.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, observer);
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() =>
        {
            handSpells.TryToggleHandSpell(user, SpellPrototype);
            spell = hands.EnumerateHeld(user).Single();
            spellNet = em.GetNetEntity(spell);

            switch (operation)
            {
                case "hand":
                    hands.IsHolding(user, spell, out var initialHand);
                    hands.SwapHands(user);
                    handTransferSucceeded = hands.TryMoveHeldEntityToActiveHand(user, initialHand);
                    break;
                case "container":
                    var bag = em.SpawnEntity(null, map.GridCoords);
                    var slot = server.System<SharedContainerSystem>().EnsureContainer<ContainerSlot>(bag, "test-slot");
                    hands.TryDropIntoContainer(user, spell, slot);
                    break;
                case "force":
                    var containers = server.System<SharedContainerSystem>();
                    containers.TryGetContainingContainer(spell, out var container);
                    containers.Remove(spell, container!, force: true);
                    break;
                case "death":
                    server.System<MobStateSystem>().ChangeMobState(user, MobState.Dead);
                    break;
                case "delete":
                    em.DeleteEntity(user);
                    break;
                default:
                    hands.TryDrop(user, spell);
                    break;
            }

            usableAfterRemoval = handSpells.IsActive(spell);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(usableAfterRemoval,
                Is.False,
                "Заклинание должно стать недействующим ещё до удаления в конце тика.");
            if (operation == "hand")
                Assert.That(handTransferSucceeded, Is.False);
        });

        // Ожидаем очистки очереди удаления на сервере и репликации на клиент.
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() => Assert.That(em.Deleted(spell), Is.True));
        await pair.Client.WaitAssertion(() =>
        {
            if (pair.Client.EntMan.TryGetEntity(spellNet, out var received))
            {
                Assert.That(pair.Client.EntMan.GetComponent<TransformComponent>(received.Value).MapID,
                    Is.EqualTo(MapId.Nullspace));
            }
        });

        await pair.CleanReturnAsync();
    }
}
