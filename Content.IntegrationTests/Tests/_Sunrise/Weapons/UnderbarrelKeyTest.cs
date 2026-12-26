using Content.IntegrationTests.Tests.Interaction;
using Content.Client.Weapons.Ranged.Components;
using Content.Shared._Sunrise.Weapons.Ranged.Underbarrel;
using Content.Shared.Input;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Weapons;

public sealed class UnderbarrelKeyTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestCase("SunriseWeaponRifleLecterGL", "GrenadeFrag")]
    [TestCase("SunriseWeaponSubMachineGunP90GL", "GrenadeEMPlauncher")]
    public async Task OpeningBreechEjectsLiveRound(string prototype, string ammunition)
    {
        var rifle = await PlaceInHands(prototype);
        var serverRifle = ToServer(rifle);
        EntityUid launcher = default, grenade = default;
        await PressKey(UnderbarrelKeyFunctions.ToggleBreech);
        await RunTicks(5);
        await Server.WaitPost(() =>
        {
            var component = SEntMan.GetComponent<UnderbarrelGunComponent>(serverRifle);
            launcher = component.LauncherEntity!.Value;
            grenade = SEntMan.SpawnEntity(ammunition, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(Server.System<UnderbarrelGunSystem>().TryLoad((serverRifle, component), grenade, SPlayer), Is.True);
        });
        await PressKey(UnderbarrelKeyFunctions.ToggleBreech);
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(grenade).ParentUid, Is.EqualTo(launcher));
            Assert.That(SEntMan.GetComponent<CartridgeAmmoComponent>(grenade).Spent, Is.False);
            Assert.That(Server.System<SharedGunSystem>().GetAmmoCount(launcher), Is.EqualTo(1));
        });
        await PressKey(UnderbarrelKeyFunctions.ToggleBreech);
        await RunTicks(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(grenade).ParentUid, Is.Not.EqualTo(launcher));
            Assert.That(SEntMan.GetComponent<CartridgeAmmoComponent>(grenade).Spent, Is.False);
            Assert.That(Server.System<SharedGunSystem>().GetAmmoCount(launcher), Is.Zero);
        });
        await Client.WaitAssertion(() =>
        {
            var component = CEntMan.GetComponent<UnderbarrelGunComponent>(ToClient(rifle));
            Assert.That(component.BreechOpen, Is.True);
            Assert.That(Client.System<SharedGunSystem>().GetAmmoCount(component.LauncherEntity!.Value), Is.Zero);
        });
    }

    [TestCase("SunriseWeaponRifleLecterGL")]
    [TestCase("SunriseWeaponSubMachineGunP90GL")]
    public async Task AlternativeFireInputShootsLauncher(string prototype)
    {
        var rifle = await PlaceInHands(prototype);
        var serverRifle = ToServer(rifle);
        EntityUid launcher = default, grenade = default;
        await Server.WaitPost(() =>
        {
            var component = SEntMan.GetComponent<UnderbarrelGunComponent>(serverRifle);
            launcher = component.LauncherEntity!.Value;
            var system = Server.System<UnderbarrelGunSystem>();
            grenade = SEntMan.SpawnEntity("GrenadeFrag", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(system.TryToggleBreech((serverRifle, component), SPlayer), Is.True);
            Assert.That(system.TryLoad((serverRifle, component), grenade, SPlayer), Is.True);
            Assert.That(system.TryToggleBreech((serverRifle, component), SPlayer), Is.True);
            Assert.That(Server.System<SharedWieldableSystem>().TryWield((serverRifle, SEntMan.GetComponent<WieldableComponent>(serverRifle)), SPlayer), Is.True);
            SCombatMode.SetInCombatMode(SPlayer, true);
        });
        await RunTicks(10);
        await PressKey(ContentKeyFunctions.AltActivateItemInWorld);
        await RunTicks(10);
        await Server.WaitAssertion(() =>
        {
            var gun = Server.System<SharedGunSystem>();
            Assert.That(gun.GetAmmoCount(launcher), Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<CartridgeAmmoComponent>(grenade).Spent, Is.True);
            Assert.That(SEntMan.GetComponent<TransformComponent>(grenade).ParentUid, Is.EqualTo(launcher));
            Assert.That(gun.TryGetGun(SPlayer, out var selected), Is.True);
            Assert.That(selected.Owner, Is.EqualTo(serverRifle));
        });
        await PressKey(UnderbarrelKeyFunctions.ToggleBreech);
        await RunTicks(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<SharedGunSystem>().GetAmmoCount(launcher), Is.Zero);
            Assert.That(SEntMan.GetComponent<TransformComponent>(grenade).ParentUid, Is.Not.EqualTo(launcher));
        });
    }

    [TestCase("SunriseWeaponRifleLecterGL")]
    [TestCase("SunriseWeaponSubMachineGunP90GL")]
    public async Task BreechKeyPredictsAndDoesNotCyclePrimaryWeapon(string prototype)
    {
        var rifle = await PlaceInHands(prototype);
        var serverRifle = ToServer(rifle);
        bool? primaryBolt = null;
        await Server.WaitAssertion(() =>
            primaryBolt = SEntMan.GetComponent<ChamberMagazineAmmoProviderComponent>(serverRifle).BoltClosed);

        await PressKey(UnderbarrelKeyFunctions.ToggleBreech);
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<UnderbarrelGunComponent>(serverRifle).BreechOpen, Is.True);
            Assert.That(SEntMan.GetComponent<ChamberMagazineAmmoProviderComponent>(serverRifle).BoltClosed, Is.EqualTo(primaryBolt));
        });
        await Client.WaitAssertion(() =>
        {
            var clientRifle = ToClient(rifle);
            Assert.That(CEntMan.GetComponent<UnderbarrelGunComponent>(clientRifle).BreechOpen, Is.True);
            var sprite = CEntMan.GetComponent<SpriteComponent>(clientRifle);
            var sprites = Client.System<SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet((clientRifle, sprite), UnderbarrelGunVisualLayers.Launcher, out var launcherLayer, false), Is.True);
            Assert.That(sprites.LayerGetRsiState((clientRifle, sprite), launcherLayer).Name, Is.EqualTo("gl-bolt-open"));
            Assert.That(sprites.LayerMapTryGet((clientRifle, sprite), GunVisualLayers.Base, out var baseLayer, false), Is.True);
            Assert.That(sprites.LayerGetRsiState((clientRifle, sprite), baseLayer).Name,
                Is.EqualTo(primaryBolt == false ? "bolt-open" : "base"));
        });

        await Server.WaitPost(() =>
        {
            var chamber = SEntMan.GetComponent<ChamberMagazineAmmoProviderComponent>(serverRifle);
            Server.System<SharedGunSystem>().SetBoltClosed(serverRifle, chamber, primaryBolt == false, SPlayer);
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var clientRifle = ToClient(rifle);
            var sprite = CEntMan.GetComponent<SpriteComponent>(clientRifle);
            var sprites = Client.System<SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet((clientRifle, sprite), UnderbarrelGunVisualLayers.Launcher, out var launcherLayer, false), Is.True);
            Assert.That(sprites.LayerGetRsiState((clientRifle, sprite), launcherLayer).Name, Is.EqualTo("gl-bolt-open"));
            Assert.That(sprites.LayerMapTryGet((clientRifle, sprite), GunVisualLayers.Base, out var baseLayer, false), Is.True);
            Assert.That(sprites.LayerGetRsiState((clientRifle, sprite), baseLayer).Name,
                Is.EqualTo(primaryBolt == false ? "base" : "bolt-open"));
        });

        await PressKey(UnderbarrelKeyFunctions.ToggleBreech);
        await RunTicks(5);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<UnderbarrelGunComponent>(serverRifle).BreechOpen, Is.False));
        await Client.WaitAssertion(() =>
        {
            var clientRifle = ToClient(rifle);
            var sprite = CEntMan.GetComponent<SpriteComponent>(clientRifle);
            var sprites = Client.System<SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet((clientRifle, sprite), UnderbarrelGunVisualLayers.Launcher, out var layer, false), Is.True);
            Assert.That(sprites.LayerGetRsiState((clientRifle, sprite), layer).Name, Is.EqualTo("gl-base"));
        });
    }
}
