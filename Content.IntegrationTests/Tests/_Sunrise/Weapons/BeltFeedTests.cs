using System.Linq;
using Content.Client.Verbs;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Sunrise.Weapons.Ranged;
using Content.Shared._Sunrise.FiringPins;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Sunrise.Weapons;

public sealed class BeltFeedTests : InteractionTest
{
    [Test]
    public async Task BeltFedWeaponsSpawnLoadedAndCanChamber()
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            foreach (var prototype in new[]
                     {
                         "WeaponLightMachineGunL6",
                         "WeaponLightMachineGunL6Worn",
                         "WeaponLightMachineGunL6Max",
                         "WeaponLightMachineGunL6MaxWorn",
                         "WeaponLightMachineGunL6Fake",
                         "WeaponLightMachineGunRPD",
                         "WeaponLightMachineGunRPDWorn",
                         "WeaponLightMachineGunM492",
                         "WeaponLightMachineGunM492Cburn",
                         "WeaponLightMachineGunM492Gamma",
                         "WeaponMachineGunLCG",
                         "WeaponLightMachineGunPirateCannon",
                     })
            {
                var gun = SEntMan.SpawnEntity(prototype, coordinates);
                var containers = SEntMan.System<SharedContainerSystem>();
                var magazine = ((ContainerSlot) containers.GetContainer(gun, "gun_magazine")).ContainedEntity;
                Assert.That(magazine, Is.Not.Null, prototype);
                var chamber = SEntMan.GetComponent<ChamberMagazineAmmoProviderComponent>(gun);
                var belt = SEntMan.GetComponent<BeltFeedComponent>(gun);
                SGun.SetBoltClosed(gun, chamber, true, SPlayer);
                Assert.That(SEntMan.System<BeltFeedSystem>().TryCycle((gun, belt), SPlayer), Is.True, prototype);
                var cartridge = SGun.GetChamberEntity(gun);
                Assert.That(cartridge, Is.Not.Null, prototype);
                var slots = SEntMan.System<ItemSlotsSystem>();
                Assert.That(slots.TryGetSlot(gun, "gun_chamber", out var chamberSlot), Is.True, prototype);
                Assert.That(SEntMan.System<EntityWhitelistSystem>().IsWhitelistFail(chamberSlot.Whitelist, cartridge.Value), Is.False, prototype);
                Assert.That(slots.TryEject(gun, "gun_magazine", SPlayer, out _), Is.False, prototype);
                SGun.SetBoltClosed(gun, chamber, false, SPlayer);
                Assert.That(slots.TryEject(gun, "gun_magazine", SPlayer, out var removedMagazine), Is.True, prototype);
                Assert.That(SEntMan.System<BeltFeedSystem>().TryCycle((gun, belt), SPlayer), Is.True, prototype);
                Assert.That(SGun.GetChamberEntity(gun), Is.Null, prototype);
                Assert.That(slots.TryInsert(gun, "gun_magazine", removedMagazine.Value, SPlayer), Is.True, prototype);
                SGun.SetBoltClosed(gun, chamber, true, SPlayer);
                Assert.That(SEntMan.System<BeltFeedSystem>().TryCycle((gun, belt), SPlayer), Is.True, prototype);
                var shot = new TakeAmmoEvent(1, [], coordinates, SPlayer);
                SEntMan.EventBus.RaiseLocalEvent(gun, shot);
                Assert.That(shot.Ammo, Has.Count.EqualTo(1), prototype);
                Assert.That(SGun.GetChamberEntity(gun), Is.Not.Null, prototype);
            }
        });
    }

    [Test]
    public async Task EmptyChainGunCanBeLoaded()
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var gun = SEntMan.SpawnEntity("WeaponMachineGunLCGEmpty", coordinates);
            var magazine = SEntMan.SpawnEntity("MagazineChainGun", coordinates);
            var chamber = SEntMan.GetComponent<ChamberMagazineAmmoProviderComponent>(gun);
            var belt = SEntMan.GetComponent<BeltFeedComponent>(gun);
            var slots = SEntMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryGetSlot(gun, "gun_chamber", out var chamberSlot), Is.True);
            var whitelist = SEntMan.System<EntityWhitelistSystem>();
            foreach (var prototype in new[]
                     {
                         "CartridgeMinigun", "CartridgeRifleImprovised", "CartridgeRiflePractice",
                         "CartridgeRifleSP", "CartridgeRifleIncendiary", "CartridgeRifleFMJ",
                         "CartridgeRifleAP", "CartridgeRifleUranium",
                     })
            {
                var cartridge = SEntMan.SpawnEntity(prototype, coordinates);
                Assert.That(whitelist.IsWhitelistFail(chamberSlot.Whitelist, cartridge), Is.False, prototype);
            }
            SGun.SetBoltClosed(gun, chamber, false, SPlayer);
            Assert.That(slots.TryInsert(gun, "gun_magazine", magazine, SPlayer), Is.True);
            SGun.SetBoltClosed(gun, chamber, true, SPlayer);
            Assert.That(SEntMan.System<BeltFeedSystem>().TryCycle((gun, belt), SPlayer), Is.True);
            Assert.That(SGun.GetChamberEntity(gun), Is.Not.Null);
        });
    }

    [Test]
    public async Task L6CycleIsReadyOnClientAndServer()
    {
        var target = await SpawnTarget("WeaponLightMachineGunL6");
        var gun = ToServer(target);

        await Server.WaitAssertion(() =>
        {
            var chamber = SEntMan.GetComponent<ChamberMagazineAmmoProviderComponent>(gun);
            var containers = SEntMan.System<SharedContainerSystem>();
            var holder = SEntMan.GetComponent<FiringPinHolderComponent>(gun);
            var oldPin = holder.PinContainer.ContainedEntities[0];
            Assert.That(containers.Remove(oldPin, holder.PinContainer), Is.True);
            var pin = SEntMan.SpawnEntity("FiringPin", SEntMan.GetComponent<TransformComponent>(gun).Coordinates);
            Assert.That(SEntMan.System<FiringPinSystem>().TryInsertPin((gun, holder), pin, SPlayer), Is.True);
            var magazine = ((ContainerSlot) containers.GetContainer(gun, "gun_magazine")).ContainedEntity;
            Assert.That(magazine, Is.Not.Null, "L6 должен появляться с коробом");
            SGun.SetBoltClosed(gun, chamber, true, SPlayer);
            Assert.That(SGun.GetChamberEntity(gun), Is.Null);
        });
        await Pair.RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var clientGun = CEntMan.GetEntity(target);
            var verbs = CEntMan.System<VerbSystem>();
            var openText = Loc.GetString("gun-chamber-bolt-open");
            var alternatives = verbs.GetLocalVerbs(clientGun, CPlayer, typeof(AlternativeVerb));
            var interactions = verbs.GetLocalVerbs(clientGun, CPlayer, typeof(InteractionVerb));
            Assert.That(alternatives.Count(verb => verb.Text == openText)
                + interactions.Count(verb => verb.Text == openText), Is.EqualTo(1));

            var belt = CEntMan.GetComponent<BeltFeedComponent>(clientGun);
            var containers = CEntMan.System<SharedContainerSystem>();
            var magazine = ((ContainerSlot) containers.GetContainer(clientGun, "gun_magazine")).ContainedEntity;
            Assert.That(magazine, Is.Not.Null);
            var count = new GetAmmoCountEvent();
            CEntMan.EventBus.RaiseLocalEvent(magazine!.Value, ref count);
            Assert.That(count.Count, Is.GreaterThan(0));
            Assert.That(CEntMan.System<BeltFeedSystem>().TryCycle((clientGun, belt), CPlayer), Is.True);
            var attempt = new AttemptShootEvent(CPlayer, null);
            CEntMan.EventBus.RaiseLocalEvent(clientGun, ref attempt);
            Assert.That(attempt.Message, Is.Null);
            Assert.That(attempt.Cancelled, Is.False);
        });

        await Server.WaitAssertion(() =>
        {
            var belt = SEntMan.GetComponent<BeltFeedComponent>(gun);
            Assert.That(SEntMan.System<BeltFeedSystem>().TryCycle((gun, belt), SPlayer), Is.True);
            Assert.That(SGun.GetChamberEntity(gun), Is.Not.Null);
            var attempt = new AttemptShootEvent(SPlayer, null);
            SEntMan.EventBus.RaiseLocalEvent(gun, ref attempt);
            Assert.That(attempt.Message, Is.Null);
            Assert.That(attempt.Cancelled, Is.False);

            var slots = SEntMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryEject(gun, "gun_magazine", SPlayer, out _), Is.False);
            var chamber = SEntMan.GetComponent<ChamberMagazineAmmoProviderComponent>(gun);
            SGun.SetBoltClosed(gun, chamber, false, SPlayer);
            Assert.That(slots.TryEject(gun, "gun_magazine", SPlayer, out var magazine), Is.True);
            var screwdriver = SEntMan.SpawnEntity("Screwdriver", SEntMan.GetComponent<TransformComponent>(gun).Coordinates);
            Assert.That(slots.TryInsert(gun, "gun_magazine", screwdriver, SPlayer), Is.False);
            Assert.That(SEntMan.System<BeltFeedSystem>().TryCycle((gun, belt), SPlayer), Is.True);
            Assert.That(SGun.GetChamberEntity(gun), Is.Null);
            Assert.That(slots.TryInsert(gun, "gun_magazine", magazine.Value, SPlayer), Is.True);
            SGun.SetBoltClosed(gun, chamber, true, SPlayer);
            attempt = new AttemptShootEvent(SPlayer, null);
            SEntMan.EventBus.RaiseLocalEvent(gun, ref attempt);
            Assert.That(attempt.Message, Is.Not.Null);
            Assert.That(SEntMan.System<BeltFeedSystem>().TryCycle((gun, belt), SPlayer), Is.True);
            Assert.That(SGun.GetChamberEntity(gun), Is.Not.Null);
            attempt = new AttemptShootEvent(SPlayer, null);
            SEntMan.EventBus.RaiseLocalEvent(gun, ref attempt);
            Assert.That(attempt.Message, Is.Null);
            Assert.That(attempt.Cancelled, Is.False);
            var shot = new TakeAmmoEvent(1, [], SEntMan.GetComponent<TransformComponent>(gun).Coordinates, SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(gun, shot);
            Assert.That(shot.Ammo, Has.Count.EqualTo(1));
            Assert.That(SGun.GetChamberEntity(gun), Is.Not.Null);
        });
    }
}
