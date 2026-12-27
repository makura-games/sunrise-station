using System.Linq;
using Content.Client.Popups;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Sunrise.Weapons;

public sealed class GloveTriggerPopupTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task HeldTriggerShowsSingleWarning()
    {
        await AddAtmosphere();
        await SpawnTarget("MobHuman");
        var gun = await PlaceInHands("WeaponPistolMk58");
        var gloves = await Spawn("ClothingHandsGlovesColorYellow", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, ToServer(gloves), "gloves"), Is.True);
        });

        await RunSeconds(2f);
        await SetCombatMode(true);
        var guns = SEntMan.System<SharedGunSystem>();
        var ammo = guns.GetAmmoCount(ToServer(gun));
        Assert.That(ammo, Is.Positive);
        await AttemptShoot(Target, false);
        Assert.That(guns.GetAmmoCount(ToServer(gun)), Is.EqualTo(ammo));

        await Client.WaitAssertion(() =>
        {
            var clientGuns = CEntMan.System<SharedGunSystem>();
            Assert.That(clientGuns.TryGetGun(CPlayer, out var held), Is.True);
            var key = held.Comp.UseKey ? EngineKeyFunctions.Use : EngineKeyFunctions.UseSecondary;
            var previous = InputSystem.CmdStates[key];
            var text = Client.ResolveDependency<ILocalizationManager>().GetString("gun-Insulated-gloves");
            var popups = CEntMan.System<PopupSystem>();

            for (var press = 1; press <= 2; press++)
            {
                try
                {
                    InputSystem.CmdStates[key] = BoundKeyState.Down;
                    for (var i = 0; i < 8; i++)
                    {
                        var fired = clientGuns.AttemptShoot(CPlayer, held, CEntMan.GetCoordinates(TargetCoords), CTarget);
                        Assert.That(fired, Is.False);
                    }
                }
                finally
                {
                    InputSystem.CmdStates[key] = previous;
                    InputManager.ViewportKeyEvent(null, new BoundKeyEventArgs(key, BoundKeyState.Up, default, false));
                }

                var labels = popups.WorldLabels.Where(label => label.Text.Contains(text)).ToArray();
                Assert.That(labels, Has.Length.EqualTo(1));
                Assert.That(labels[0].Repeats, Is.EqualTo(press));
            }
        });
    }
}
