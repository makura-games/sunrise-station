using System.Collections.Generic;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.FiringPins;
using Content.Shared._Sunrise.FiringPins.Functionality;
using Content.Shared.AlertLevel;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Mindshield.Components;
using Content.Shared.Mindshield;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Objectives.Components;
using Content.Shared.Random;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Upgrades.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.FiringPins;

public sealed class FiringPinTests : InteractionTest
{
    private static readonly ProtoId<NpcFactionPrototype> Syndicate = "Syndicate";
    private static readonly ProtoId<WeightedRandomPrototype> ThiefObjectiveGroupItem = "ThiefObjectiveGroupItem";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: TestGammaFiringPinStation
  parent: [BaseStation, BaseStationAlertLevels]
";

    [Test]
    public async Task ScrewdriverRemovesUpgradeBeforeFiringPin()
    {
        EntityUid gun = default;
        EntityUid screwdriver = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            gun = SEntMan.SpawnEntity("WeaponProtoKineticAccelerator", coordinates);
            screwdriver = SEntMan.SpawnEntity("Screwdriver", coordinates);
            var upgrade = SEntMan.SpawnEntity("PKAUpgradeDamage", coordinates);
            var holder = SEntMan.GetComponent<FiringPinHolderComponent>(gun);
            var upgradeable = SEntMan.GetComponent<UpgradeableGunComponent>(gun);
            holder.PinExtractionDelay = 0.2f;
            Assert.That(holder.PinContainer.ContainedEntities, Has.Count.EqualTo(1));
            Assert.That(SEntMan.System<SharedContainerSystem>().Insert(upgrade,
                SEntMan.System<SharedContainerSystem>().GetContainer(gun, upgradeable.UpgradesContainerId)), Is.True);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, screwdriver), Is.True);
            var interaction = new InteractUsingEvent(SPlayer, screwdriver, gun, coordinates);
            SEntMan.EventBus.RaiseLocalEvent(gun, interaction);
            Assert.That(interaction.Handled, Is.True);
        });

        await Pair.RunTicksSync(90);

        await Server.WaitAssertion(() =>
        {
            var holder = SEntMan.GetComponent<FiringPinHolderComponent>(gun);
            var upgradeable = SEntMan.GetComponent<UpgradeableGunComponent>(gun);
            Assert.That(SEntMan.System<SharedContainerSystem>().GetContainer(gun, upgradeable.UpgradesContainerId).ContainedEntities, Is.Empty);
            Assert.That(holder.PinContainer.ContainedEntities, Has.Count.EqualTo(1));
            var interaction = new InteractUsingEvent(SPlayer, screwdriver, gun, SEntMan.GetComponent<TransformComponent>(gun).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(gun, interaction);
            Assert.That(interaction.Handled, Is.True);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<FiringPinHolderComponent>(gun).PinContainer.ContainedEntities, Is.Empty));
    }

    [Test]
    public async Task RemovalCompletesWhenPinDoesNotChange()
    {
        EntityUid gun = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            gun = SEntMan.SpawnEntity("WeaponSubMachineGunC20r", coordinates);
            var holder = SEntMan.GetComponent<FiringPinHolderComponent>(gun);
            holder.PinExtractionDelay = 0.2f;
            var screwdriver = SEntMan.SpawnEntity("Screwdriver", coordinates);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, screwdriver), Is.True);
            Assert.That(SEntMan.System<FiringPinSystem>().TryRemovePin((gun, holder), screwdriver, SPlayer), Is.True);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            var holder = SEntMan.GetComponent<FiringPinHolderComponent>(gun);
            Assert.That(holder.PinContainer.ContainedEntities, Is.Empty);
            Assert.That(holder.ActivePinRemovals, Is.Empty);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task RemovalDoesNotRemoveChangedPin(bool reinsertOriginal)
    {
        EntityUid gun = default;
        EntityUid replacement = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            gun = SEntMan.SpawnEntity("WeaponSubMachineGunC20r", coordinates);
            var holder = SEntMan.GetComponent<FiringPinHolderComponent>(gun);
            holder.PinExtractionDelay = 0.2f;
            var system = SEntMan.System<FiringPinSystem>();
            var containers = SEntMan.System<SharedContainerSystem>();
            var original = system.FiringPins((gun, holder))[0];
            var screwdriver = SEntMan.SpawnEntity("Screwdriver", coordinates);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, screwdriver), Is.True);
            Assert.That(system.TryRemovePin((gun, holder), screwdriver, SPlayer), Is.True);
            var secondUser = SEntMan.SpawnEntity("InteractionTestMob", coordinates);
            var secondScrewdriver = SEntMan.SpawnEntity("Screwdriver", coordinates);
            Assert.That(HandSys.TryPickupAnyHand(secondUser, secondScrewdriver), Is.True);
            Assert.That(system.TryRemovePin((gun, holder), secondScrewdriver, secondUser), Is.True);
            Assert.That(holder.ActivePinRemovals, Has.Count.EqualTo(2));
            var firstRemoval = holder.ActivePinRemovals[0];
            var secondRemoval = holder.ActivePinRemovals[1];
            Assert.That(containers.Remove(original, holder.PinContainer), Is.True);
            Assert.That(holder.ActivePinRemovals, Is.Empty);
            Assert.That(DoAfterSys.IsRunning(firstRemoval), Is.False);
            Assert.That(DoAfterSys.IsRunning(secondRemoval), Is.False);
            replacement = reinsertOriginal ? original : SEntMan.SpawnEntity("FiringPinPistol", coordinates);
            Assert.That(containers.Insert(replacement, holder.PinContainer), Is.True);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            var holder = SEntMan.GetComponent<FiringPinHolderComponent>(gun);
            Assert.That(holder.PinContainer.ContainedEntities, Does.Contain(replacement));
        });
    }

    [Test]
    public async Task PinInsertionRejectsLockedOccupiedAndIncompatibleHolders()
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var gun = SEntMan.SpawnEntity("WeaponSubMachineGunC20r", coordinates);
            var holder = SEntMan.GetComponent<FiringPinHolderComponent>(gun);
            var system = SEntMan.System<FiringPinSystem>();
            var pin = SEntMan.SpawnEntity("FiringPinPistol", coordinates);
            Assert.That(system.TryInsertPin((gun, holder), pin, SPlayer), Is.False);
            var oldPin = system.FiringPins((gun, holder))[0];
            Assert.That(SEntMan.System<SharedContainerSystem>().Remove(oldPin, holder.PinContainer), Is.True);
            holder.PinLocked = true;
            Assert.That(system.TryInsertPin((gun, holder), pin, SPlayer), Is.False);
            holder.PinLocked = false;
            var incompatible = SEntMan.SpawnEntity("FiringPinLaser", coordinates);
            Assert.That(system.TryInsertPin((gun, holder), incompatible, SPlayer), Is.False);
            Assert.That(system.TryInsertPin((gun, holder), pin, SPlayer), Is.True);
        });
    }

    [Test]
    public async Task FiringPinStealObjectivesUseCorrectTargets()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var group = prototypes.Index(ThiefObjectiveGroupItem);
            Assert.That(group.Weights, Does.ContainKey("FiringPinStealObjective"));
            Assert.That(group.Weights, Does.ContainKey("FiringPinAdvancedLaserStealObjective"));
            Assert.That(group.Weights, Does.ContainKey("CaptainSwordStealObjective"));

            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            foreach (var id in new[] { "FiringPin", "FiringPinPistol", "FiringPinLaser", "FiringPinExpedition" })
            {
                var pin = SEntMan.SpawnEntity(id, coordinates);
                Assert.That(SEntMan.GetComponent<StealTargetComponent>(pin).StealGroup.Id, Is.EqualTo("FiringPin"), id);
            }

            var advanced = SEntMan.SpawnEntity("FiringPinAdvancedLaser", coordinates);
            Assert.That(SEntMan.GetComponent<StealTargetComponent>(advanced).StealGroup.Id, Is.EqualTo("FiringPinAdvancedLaser"));
        });
    }

    [Test]
    public async Task ProtoKineticWeaponsHaveExpeditionPins()
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var prototypes = new[]
            {
                "WeaponProtoKineticAccelerator",
                "WeaponProtoKineticShotgun",
                "WeaponProtoKineticRepeater",
                "WeaponProtoKineticHeavy",
                "WeaponProtoKineticAcceleratorBorg",
            };
            var guns = new List<(EntityUid Gun, EntityUid Pin)>();
            var containers = SEntMan.System<SharedContainerSystem>();
            foreach (var prototype in prototypes)
            {
                var gun = SEntMan.SpawnEntity(prototype, coordinates);
                var holder = SEntMan.GetComponent<FiringPinHolderComponent>(gun);
                var pins = SEntMan.System<FiringPinSystem>().FiringPins((gun, holder));
                Assert.That(pins, Has.Length.EqualTo(1), prototype);
                Assert.That(SEntMan.HasComponent<FiringPinExpeditionComponent>(pins[0]), Is.True, prototype);
                Assert.That(SEntMan.HasComponent<FiringPinShotCounterComponent>(pins[0]), Is.True, prototype);
                if (prototype != "WeaponProtoKineticAcceleratorBorg")
                    Assert.That(containers.TryGetContainer(gun, "upgrades", out _), Is.True, prototype);

                var attempt = new FiringPinFireAttemptEvent(SPlayer, gun);
                SEntMan.EventBus.RaiseLocalEvent(pins[0], ref attempt);
                Assert.That(attempt.Cancelled, Is.False, prototype);
                guns.Add((gun, pins[0]));
            }

            var station = SEntMan.SpawnEntity("TestGammaFiringPinStation", MapCoordinates.Nullspace);
            var stations = SEntMan.System<StationSystem>();
            stations.AddGridToStation(station, MapData.Grid);
            try
            {
                foreach (var (gun, pin) in guns)
                {
                    var attempt = new FiringPinFireAttemptEvent(SPlayer, gun);
                    SEntMan.EventBus.RaiseLocalEvent(pin, ref attempt);
                    Assert.That(attempt.Cancelled, Is.True);
                }
            }
            finally
            {
                stations.RemoveGridFromStation(station, MapData.Grid);
                SEntMan.DeleteEntity(station);
            }
        });
    }

    [Test]
    public async Task GammaPinCannotBeRemovedWithScrewdriver()
    {
        var target = await SpawnTarget("WeaponLightMachineGunM492Gamma");
        var gun = ToServer(target);
        var holder = SEntMan.GetComponent<FiringPinHolderComponent>(gun);
        var pins = SEntMan.System<FiringPinSystem>().FiringPins((gun, holder));
        Assert.That(pins, Has.Length.EqualTo(1));

        await InteractUsing("Screwdriver");

        var remaining = SEntMan.System<FiringPinSystem>().FiringPins((gun, holder));
        Assert.That(remaining, Is.EqualTo(pins));
    }

    [Test]
    public async Task GammaPinRequiresMindShieldAndAllowedStationAlert()
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var gun = SEntMan.SpawnEntity("WeaponLightMachineGunM492Gamma", coordinates);
            var holder = SEntMan.GetComponent<FiringPinHolderComponent>(gun);
            var pins = SEntMan.System<FiringPinSystem>().FiringPins((gun, holder));
            Assert.That(holder.PinLocked, Is.True);
            Assert.That(pins, Has.Length.EqualTo(1));

            var station = SEntMan.SpawnEntity("TestGammaFiringPinStation", MapCoordinates.Nullspace);
            var stations = SEntMan.System<StationSystem>();
            var alerts = SEntMan.System<AlertLevelSystem>();
            stations.AddGridToStation(station, MapData.Grid);
            try
            {
                bool CanFire()
                {
                    var attempt = new FiringPinFireAttemptEvent(SPlayer, gun);
                    SEntMan.EventBus.RaiseLocalEvent(pins[0], ref attempt);
                    return !attempt.Cancelled;
                }

                alerts.SetLevel(station, "Gamma", playSound: false, announce: false, force: true);
                Assert.That(CanFire(), Is.False);

                SEntMan.EnsureComponent<FakeMindShieldComponent>(SPlayer);
                var toggle = new FakeMindShieldToggleEvent { Performer = SPlayer };
                SEntMan.EventBus.RaiseLocalEvent(SPlayer, toggle);
                Assert.That(CanFire(), Is.True);

                alerts.SetLevel(station, "DeltaNuke", playSound: false, announce: false, force: true);
                Assert.That(CanFire(), Is.True);
                alerts.SetLevel(station, "Epsilon", playSound: false, announce: false, force: true);
                Assert.That(CanFire(), Is.True);
                alerts.SetLevel(station, "Red", playSound: false, announce: false, force: true);
                Assert.That(CanFire(), Is.False);
            }
            finally
            {
                stations.RemoveGridFromStation(station, MapData.Grid);
                SEntMan.DeleteEntity(station);
            }
        });
    }

    [Test]
    public async Task SyndicateWeaponGetsRestrictedPin()
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var gun = SEntMan.SpawnEntity("WeaponSubMachineGunC20r", coordinates);
            var holder = SEntMan.GetComponent<FiringPinHolderComponent>(gun);
            var pins = SEntMan.System<FiringPinSystem>().FiringPins((gun, holder));

            Assert.That(holder.PinExtractionDelay, Is.EqualTo(45f));
            Assert.That(pins, Has.Length.EqualTo(1));
            Assert.That(SEntMan.GetComponent<FiringPinComponent>(pins[0]).PinType, Is.EqualTo("Syndicate"));

            var attempt = new FiringPinFireAttemptEvent(SPlayer, gun);
            SEntMan.EventBus.RaiseLocalEvent(pins[0], ref attempt);
            Assert.That(attempt.Cancelled, Is.True);

            SEntMan.System<NpcFactionSystem>().AddFaction(SPlayer, Syndicate);
            attempt = new FiringPinFireAttemptEvent(SPlayer, gun);
            SEntMan.EventBus.RaiseLocalEvent(pins[0], ref attempt);
            Assert.That(attempt.Cancelled, Is.False);

            var toy = SEntMan.SpawnEntity("WeaponSubMachineGunC20rFake", coordinates);
            var toyHolder = SEntMan.GetComponent<FiringPinHolderComponent>(toy);
            var toyPins = SEntMan.System<FiringPinSystem>().FiringPins((toy, toyHolder));
            Assert.That(toyHolder.PinExtractionDelay, Is.EqualTo(10f));
            Assert.That(toyPins, Has.Length.EqualTo(1));
            Assert.That(SEntMan.GetComponent<FiringPinComponent>(toyPins[0]).PinType, Is.EqualTo("Pistol"));

            var l6 = SEntMan.SpawnEntity("WeaponLightMachineGunL6", coordinates);
            var l6Holder = SEntMan.GetComponent<FiringPinHolderComponent>(l6);
            var l6Pins = SEntMan.System<FiringPinSystem>().FiringPins((l6, l6Holder));
            Assert.That(l6Holder.PinExtractionDelay, Is.EqualTo(45f));
            Assert.That(l6Pins, Has.Length.EqualTo(1));
            Assert.That(SEntMan.GetComponent<FiringPinComponent>(l6Pins[0]).PinType, Is.EqualTo("Syndicate"));

            var toyL6 = SEntMan.SpawnEntity("WeaponLightMachineGunL6Fake", coordinates);
            var toyL6Holder = SEntMan.GetComponent<FiringPinHolderComponent>(toyL6);
            var toyL6Pins = SEntMan.System<FiringPinSystem>().FiringPins((toyL6, toyL6Holder));
            Assert.That(toyL6Holder.PinExtractionDelay, Is.EqualTo(10f));
            Assert.That(toyL6Pins, Has.Length.EqualTo(1));
            Assert.That(SEntMan.GetComponent<FiringPinComponent>(toyL6Pins[0]).PinType, Is.EqualTo("Rifle"));
        });
    }

    [Test]
    public async Task TestRangeRequiresNearbyTargetAndCountsShots()
    {
        EntityUid gun = default;
        EntityUid pin = default;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            gun = SEntMan.SpawnEntity("WeaponSubMachineGunC20r", coordinates);
            pin = SEntMan.SpawnEntity("FiringPinTestRange", coordinates);
            var holder = SEntMan.GetComponent<FiringPinHolderComponent>(gun);
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.Remove(holder.PinContainer.ContainedEntities[0], holder.PinContainer), Is.True);
            Assert.That(containers.Insert(pin, holder.PinContainer), Is.True);

            var attempt = new FiringPinFireAttemptEvent(SPlayer, gun);
            SEntMan.EventBus.RaiseLocalEvent(pin, ref attempt);
            Assert.That(attempt.Cancelled, Is.True);

            var hackedPin = SEntMan.SpawnEntity("FiringPinTestRange", coordinates);
            var emag = new GotEmaggedEvent(SPlayer, EmagType.Interaction);
            SEntMan.EventBus.RaiseLocalEvent(hackedPin, ref emag);
            Assert.That(emag.Handled, Is.True);
            attempt = new FiringPinFireAttemptEvent(SPlayer, gun);
            SEntMan.EventBus.RaiseLocalEvent(hackedPin, ref attempt);
            Assert.That(attempt.Cancelled, Is.False);

            SEntMan.SpawnEntity("TargetHuman", coordinates);
        });
        await Pair.RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            var attempt = new FiringPinFireAttemptEvent(SPlayer, gun);
            SEntMan.EventBus.RaiseLocalEvent(pin, ref attempt);
            Assert.That(attempt.Cancelled, Is.False);

            var shot = new GunShotEvent(SPlayer, [(null, new AmmoComponent()), (null, new AmmoComponent())]);
            SEntMan.EventBus.RaiseLocalEvent(gun, ref shot);
            Assert.That(SEntMan.GetComponent<FiringPinShotCounterComponent>(pin).ShotsFired, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task MindShieldPinAcceptsEnabledFakeImplant()
    {
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var gun = SEntMan.SpawnEntity("WeaponSubMachineGunC20r", coordinates);
            var pin = SEntMan.SpawnEntity("FiringPinMindShield", coordinates);

            var attempt = new FiringPinFireAttemptEvent(SPlayer, gun);
            SEntMan.EventBus.RaiseLocalEvent(pin, ref attempt);
            Assert.That(attempt.Cancelled, Is.True);

            SEntMan.EnsureComponent<FakeMindShieldComponent>(SPlayer);
            attempt = new FiringPinFireAttemptEvent(SPlayer, gun);
            SEntMan.EventBus.RaiseLocalEvent(pin, ref attempt);
            Assert.That(attempt.Cancelled, Is.True);

            var toggle = new FakeMindShieldToggleEvent { Performer = SPlayer };
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, toggle);
            attempt = new FiringPinFireAttemptEvent(SPlayer, gun);
            SEntMan.EventBus.RaiseLocalEvent(pin, ref attempt);
            Assert.That(attempt.Cancelled, Is.False);
            Assert.That(SEntMan.HasComponent<FiringPinShotCounterComponent>(pin), Is.False);
        });
    }
}
