using System.Linq;
using Content.Client.Popups;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Sunrise.Weapons.Ranged;
using Content.Shared.Inventory;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Sunrise.Weapons;

public sealed class GloveTriggerPopupTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          parent: WeaponPistolMk58
          id: SunriseTestMk58BigTrigger
          components:
          - type: Gun
            bigTrigger: true
        """;

    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public async Task HeldTriggerShowsSingleWarning(bool wearGloves, bool thickFingers)
    {
        await AddAtmosphere();
        await SpawnTarget("MobHuman");
        var guns = SEntMan.System<SharedGunSystem>();

        async Task<EntityUid> PrepareGun(string prototype)
        {
            var uid = ToServer(await PlaceInHands(prototype));
            await Server.WaitPost(() => guns.SetBoltClosed(uid, SEntMan.GetComponent<ChamberMagazineAmmoProviderComponent>(uid), true));
            await RunSeconds(2f);
            return uid;
        }

        var gun = await PrepareGun("WeaponPistolMk58");
        if (thickFingers)
            await Server.WaitPost(() => SEntMan.AddComponent<ThickFingersComponent>(SPlayer));

        if (wearGloves)
        {
            var gloves = await Spawn("ClothingHandsGlovesColorYellow", PlayerCoords);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, ToServer(gloves), "gloves"), Is.True);
            });
        }

        await SetCombatMode(true);
        var ammo = guns.GetAmmoCount(gun);
        Assert.That(ammo, Is.Positive);
        await AttemptShoot(Target, false);
        Assert.That(guns.GetAmmoCount(gun), Is.EqualTo(ammo));

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<ThickFingersComponent>(CPlayer), Is.EqualTo(thickFingers));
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

        // Меняем только размер скобы, сохраняя модель оружия и ограничения стрелка.
        var large = await PrepareGun("SunriseTestMk58BigTrigger");
        var loaded = guns.GetAmmoCount(large);
        Assert.That(loaded, Is.Positive);
        await AttemptShoot(Target);
        Assert.That(guns.GetAmmoCount(large), Is.LessThan(loaded));
    }
}
