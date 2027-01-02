using System.Numerics;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Sunrise.Antags.Abductor;
using Content.Shared._Sunrise.Antags.Abductor;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Objectives;
using Content.Shared.Pinpointer;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Abductor;

[TestFixture]
public sealed class AbductorMessageDeviceTest : InteractionTest
{
    private static readonly EntProtoId DevicePrototype = "AbductorMessageDevice";
    private static readonly EntProtoId ConsolePrototype = "AbductorHumanObservationConsole";
    private static readonly EntProtoId UniformPrototype = "ClothingUniformJumpsuitAbductor";
    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    protected override string PlayerPrototype => "MobAbductor";

    [Test]
    public async Task MessageModeTargetsAnyoneButControlRequiresGland()
    {
        Assert.That(SProtoMan.TryIndex<EntityPrototype>(DevicePrototype, out _), Is.True);
        var item = await PlaceInHands(DevicePrototype);
        var target = await SpawnTarget("MobHuman");
        var serverItem = ToServer(item);
        var serverTarget = ToServer(target);

        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(serverTarget).Coordinates;
            var beforeSurgery = new AfterInteractEvent(SPlayer, serverItem, serverTarget, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(serverItem, beforeSurgery);
            Assert.That(beforeSurgery.Handled, Is.True);

            var messageCooldown = SEntMan.EnsureComponent<AbductorMessageCooldownComponent>(serverTarget);
            messageCooldown.NextMessageAt = TimeSpan.MaxValue;
            var blockedMessage = new AfterInteractEvent(SPlayer, serverItem, serverTarget, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(serverItem, blockedMessage);
            Assert.That(blockedMessage.Handled, Is.False);

            var switchMode = new UseInHandEvent(SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(serverItem, switchMode);
            Assert.That(switchMode.Handled, Is.True);
            Assert.That(SEntMan.GetComponent<AbductorMessageDeviceComponent>(serverItem).ControlMode, Is.True);
            var controlBeforeSurgery = new AfterInteractEvent(SPlayer, serverItem, serverTarget, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(serverItem, controlBeforeSurgery);
            Assert.That(controlBeforeSurgery.Handled, Is.False);

            var victim = SEntMan.EnsureComponent<AbductorVictimComponent>(serverTarget);
            victim.WasImplanted = true;
            victim.Organ = AbductorOrganType.Health;
            var afterSurgery = new AfterInteractEvent(SPlayer, serverItem, serverTarget, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(serverItem, afterSurgery);
            Assert.That(afterSurgery.Handled, Is.True);

            var order = SEntMan.EnsureComponent<AbductorControlOrderComponent>(serverTarget);
            order.Order = "Test command";
            order.ExpiresAt = TimeSpan.MaxValue;
            order.NextOrderAt = TimeSpan.MaxValue;
            var duringCooldown = new AfterInteractEvent(SPlayer, serverItem, serverTarget, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(serverItem, duringCooldown);
            Assert.That(duringCooldown.Handled, Is.False);

            var objectives = new Dictionary<string, List<ObjectiveInfo>>();
            var info = new AbductorCharacterInfoEvent(objectives);
            SEntMan.EventBus.RaiseLocalEvent(serverTarget, ref info);
            Assert.That(objectives.Values.SelectMany(x => x).Single().Description, Is.EqualTo("Test command"));

            order.ExpiresAt = TimeSpan.Zero;
            objectives.Clear();
            SEntMan.EventBus.RaiseLocalEvent(serverTarget, ref info);
            Assert.That(objectives, Is.Empty);

            SEntMan.EventBus.RaiseLocalEvent(serverItem, new UseInHandEvent(SPlayer));
            messageCooldown.NextMessageAt = TimeSpan.Zero;
            var afterMessageCooldown = new AfterInteractEvent(SPlayer, serverItem, serverTarget, coords, true);
            SEntMan.EventBus.RaiseLocalEvent(serverItem, afterMessageCooldown);
            Assert.That(afterMessageCooldown.Handled, Is.True);
        });
    }

    [Test]
    public async Task EyeUsesCommunicatorInPocket()
    {
        var target = await SpawnTarget("MobHuman");
        var serverTarget = ToServer(target);

        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var uniform = SSpawnAtPosition(UniformPrototype, coords);
            var device = SSpawnAtPosition(DevicePrototype, coords);
            Assert.That(_inventory.TryEquip(SPlayer, uniform, "jumpsuit"), Is.True);
            Assert.That(_inventory.TryEquip(SPlayer, device, "pocket1"), Is.True);

            var victim = SEntMan.EnsureComponent<AbductorVictimComponent>(serverTarget);
            victim.WasImplanted = true;
            var outsideEye = new AbductorSendMessageActionEvent { Performer = SPlayer, Target = serverTarget };
            SEntMan.EventBus.RaiseEvent(EventSource.Local, outsideEye);
            Assert.That(outsideEye.Handled, Is.False);

            var console = SSpawnAtPosition(ConsolePrototype, coords);
            var beacon = new SharedNavMapSystem.NavMapBeacon(SEntMan.GetNetEntity(serverTarget), Color.White, "", Vector2.Zero);
            var view = new AbductorBeaconChosenBuiMsg
            {
                Actor = SPlayer,
                UiKey = AbductorCameraConsoleUIKey.Key,
                Beacon = beacon,
            };
            SEntMan.EventBus.RaiseLocalEvent(console, view);

            victim.WasImplanted = false;
            var unoperated = new AbductorSendMessageActionEvent { Performer = SPlayer, Target = serverTarget };
            SEntMan.EventBus.RaiseEvent(EventSource.Local, unoperated);
            Assert.That(unoperated.Handled, Is.True);

            victim.WasImplanted = true;
            var message = new AbductorSendMessageActionEvent { Performer = SPlayer, Target = serverTarget };
            SEntMan.EventBus.RaiseEvent(EventSource.Local, message);
            Assert.That(message.Handled, Is.True);
        });
    }
}
