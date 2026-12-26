using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared._Sunrise.Weapons.Ranged.Underbarrel;
using Content.Shared.CombatMode;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Sunrise.Weapons;

[TestFixture]
public sealed class UnderbarrelGunTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true };

    [Test]
    public async Task AlternativeFireRequiresCombatClosedBreechAndWield()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitPost(() =>
        {
            var user = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            var rifle = SEntMan.SpawnEntity("SunriseWeaponRifleLecterGL", map.GridCoords);
            var grenade = SEntMan.SpawnEntity("GrenadeFrag", map.GridCoords);
            var hands = Server.System<SharedHandsSystem>();
            var system = Server.System<UnderbarrelGunSystem>();
            var guns = Server.System<SharedGunSystem>();
            Assert.That(hands.TryPickupAnyHand(user, rifle), Is.True);
            var component = SEntMan.GetComponent<UnderbarrelGunComponent>(rifle);
            var launcher = component.LauncherEntity!.Value;
            var target = map.GridCoords.Offset(new Vector2(3, 0));
            Assert.That(system.TryToggleBreech((rifle, component), user), Is.True);
            Assert.That(system.TryLoad((rifle, component), grenade, user), Is.True);

            var normal = new UnderbarrelAltFireEvent(user, target, null);
            SEntMan.EventBus.RaiseLocalEvent(rifle, ref normal);
            Assert.That(normal.Handled, Is.False);
            Server.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            var open = new UnderbarrelAltFireEvent(user, target, null);
            SEntMan.EventBus.RaiseLocalEvent(rifle, ref open);
            Assert.That(open.Handled, Is.True);
            Assert.That(guns.GetAmmoCount(launcher), Is.EqualTo(1));
            Assert.That(system.TryToggleBreech((rifle, component), user), Is.True);
            Assert.That(system.TryAltFire((rifle, component), user, target), Is.False);
            Assert.That(Server.System<SharedWieldableSystem>().TryWield((rifle, SEntMan.GetComponent<WieldableComponent>(rifle)), user), Is.True);
            var shot = new UnderbarrelAltFireEvent(user, target, null);
            SEntMan.EventBus.RaiseLocalEvent(rifle, ref shot);
            Assert.That(shot.Handled, Is.True);
            Assert.That(guns.GetAmmoCount(launcher), Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<CartridgeAmmoComponent>(grenade).Spent, Is.True);
            Assert.That(SEntMan.GetComponent<TransformComponent>(grenade).ParentUid, Is.EqualTo(launcher));
            Assert.That(system.TryToggleBreech((rifle, component), user), Is.True);
            Assert.That(guns.GetAmmoCount(launcher), Is.Zero);
            Assert.That(SEntMan.GetComponent<TransformComponent>(grenade).ParentUid, Is.Not.EqualTo(launcher));
            Assert.That(guns.TryGetGun(user, out var selected), Is.True);
            Assert.That(selected.Owner, Is.EqualTo(rifle));
        });
    }

    [Test]
    public async Task InternalGunAndModeReplicateToClient()
    {
        var map = await Pair.CreateTestMap();
        var underbarrel = Server.System<UnderbarrelGunSystem>();
        var hands = Server.System<SharedHandsSystem>();
        EntityUid user = default, rifle = default, launcher = default;
        NetEntity netUser = default, netRifle = default, netLauncher = default;

        await Server.WaitPost(() =>
        {
            user = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            Server.PlayerMan.SetAttachedEntity(Pair.Player!, user);
            rifle = SEntMan.SpawnEntity("SunriseWeaponRifleLecterGL", map.GridCoords);
            var grenade = SEntMan.SpawnEntity("GrenadeFrag", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, rifle), Is.True);
            var component = SEntMan.GetComponent<UnderbarrelGunComponent>(rifle);
            launcher = component.LauncherEntity!.Value;
            Assert.That(underbarrel.TryToggleBreech((rifle, component), user), Is.True);
            Assert.That(underbarrel.TryLoad((rifle, component), grenade, user), Is.True);
            Assert.That(underbarrel.TryToggleBreech((rifle, component), user), Is.True);
            Assert.That(underbarrel.TryToggle((rifle, component), user), Is.True);
            netUser = SEntMan.GetNetEntity(user);
            netRifle = SEntMan.GetNetEntity(rifle);
            netLauncher = SEntMan.GetNetEntity(launcher);
        });

        await Pair.RunTicksSync(10);
        await Pair.SyncTicks(targetDelta: 1);
        await Client.WaitAssertion(() =>
        {
            var clientRifle = CEntMan.GetEntity(netRifle);
            var clientLauncher = CEntMan.GetEntity(netLauncher);
            var component = CEntMan.GetComponent<UnderbarrelGunComponent>(clientRifle);
            var gun = Client.System<SharedGunSystem>();
            Assert.That(component.Active, Is.True);
            Assert.That(component.BreechOpen, Is.False);
            Assert.That(component.LauncherEntity, Is.EqualTo(clientLauncher));
            Assert.That(gun.GetAmmoCount(clientLauncher), Is.EqualTo(1));
            Assert.That(gun.TryGetGun(CEntMan.GetEntity(netUser), out var selected), Is.True);
            Assert.That(selected.Owner, Is.EqualTo(clientLauncher));
        });
    }

    [Test]
    public async Task SwitchLoadEjectAndFire()
    {
        var map = await Pair.CreateTestMap();
        var underbarrel = Server.System<UnderbarrelGunSystem>();
        var gun = Server.System<SharedGunSystem>();
        var hands = Server.System<SharedHandsSystem>();
        var wield = Server.System<SharedWieldableSystem>();
        EntityUid user = default, rifle = default, launcher = default, frag = default, lessLethal = default, handGrenade = default;

        await Server.WaitPost(() =>
        {
            user = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            rifle = SEntMan.SpawnEntity("SunriseWeaponRifleLecterGL", map.GridCoords);
            frag = SEntMan.SpawnEntity("GrenadeFrag", map.GridCoords);
            lessLethal = SEntMan.SpawnEntity("GrenadeEMPlauncher", map.GridCoords);
            handGrenade = SEntMan.SpawnEntity("GrenadeIncendiary", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, rifle), Is.True);
            launcher = SEntMan.GetComponent<UnderbarrelGunComponent>(rifle).LauncherEntity!.Value;
        });

        await Server.WaitPost(() =>
        {
            var component = SEntMan.GetComponent<UnderbarrelGunComponent>(rifle);
            var entity = (rifle, component);
            Assert.That(gun.TryGetGun(user, out var selected), Is.True);
            Assert.That(selected.Owner, Is.EqualTo(rifle));
            Assert.That(underbarrel.TryLoad(entity, frag, user), Is.False);
            Assert.That(underbarrel.TryToggleBreech(entity, user), Is.True);
            Assert.That(underbarrel.TryLoad(entity, handGrenade, user), Is.False);
            var interaction = new InteractUsingEvent(user, frag, rifle, map.GridCoords);
            SEntMan.EventBus.RaiseLocalEvent(rifle, interaction);
            Assert.That(interaction.Handled, Is.True);
            Assert.That(gun.GetAmmoCount(launcher), Is.EqualTo(1));
            Assert.That(underbarrel.TryLoad(entity, lessLethal, user), Is.False);
            Assert.That(underbarrel.TryToggleBreech(entity, user), Is.True);
            Assert.That(gun.GetAmmoCount(launcher), Is.EqualTo(1));
            Assert.That(underbarrel.TryToggleBreech(entity, user), Is.True);
            Assert.That(gun.GetAmmoCount(launcher), Is.Zero);
            Assert.That(SEntMan.GetComponent<CartridgeAmmoComponent>(frag).Spent, Is.False);
            Assert.That(SEntMan.GetComponent<TransformComponent>(frag).ParentUid, Is.Not.EqualTo(launcher));
            Assert.That(underbarrel.TryLoad(entity, lessLethal, user), Is.True);
            Assert.That(underbarrel.TryToggle(entity, user), Is.True);
            Assert.That(gun.TryGetGun(user, out selected), Is.True);
            Assert.That(selected.Owner, Is.EqualTo(launcher));
            Assert.That(gun.AttemptShoot(user, selected, map.GridCoords.Offset(new Vector2(3, 0))), Is.False);
            Assert.That(gun.GetAmmoCount(launcher), Is.EqualTo(1));
            Assert.That(underbarrel.TryToggleBreech(entity, user), Is.True);
            Assert.That(gun.AttemptShoot(user, selected, map.GridCoords.Offset(new Vector2(3, 0))), Is.False);
            Assert.That(wield.TryWield((rifle, SEntMan.GetComponent<WieldableComponent>(rifle)), user), Is.True);
        });

        await Pair.RunSeconds(1.2f);
        await Server.WaitPost(() =>
        {
            var component = SEntMan.GetComponent<UnderbarrelGunComponent>(rifle);
            var entity = (rifle, component);
            Assert.That(gun.TryGetGun(user, out var selected), Is.True);
            Assert.That(gun.AttemptShoot(user, selected, map.GridCoords.Offset(new Vector2(3, 0))), Is.True);
            Assert.That(gun.GetAmmoCount(launcher), Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<CartridgeAmmoComponent>(lessLethal).Spent, Is.True);
            Assert.That(underbarrel.TryToggleBreech(entity, user), Is.True);
            Assert.That(gun.GetAmmoCount(launcher), Is.Zero);
            Assert.That(underbarrel.TryToggle(entity, user), Is.True);
            Assert.That(gun.TryGetGun(user, out selected), Is.True);
            Assert.That(selected.Owner, Is.EqualTo(rifle));
            var mapInit = new MapInitEvent();
            SEntMan.EventBus.RaiseLocalEvent(rifle, mapInit);
            Assert.That(component.LauncherEntity, Is.EqualTo(launcher));
        });
    }
}
