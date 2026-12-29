using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Weapons.Melee;
using Content.IntegrationTests.Tests.Helpers;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared.CombatMode;
using Content.Shared.Execution;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;

namespace Content.IntegrationTests.Tests._Sunrise.Combat;

public sealed class CombatActionTest : InteractionTest
{
    private sealed class InputListenerSystem : TestListenerSystem<MartialInputEvent>;

    [TestPrototypes]
    private const string CustomHugTarget = """
        - type: entity
          parent: MobHuman
          id: SunriseReviewCustomHug
          components:
          - type: InteractionPopup
            countsAsHug: true
            interactSuccessString: petting-success-generic
        """;

    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task SelfDisarmRequiresNewPress()
    {
        await Client.WaitAssertion(() =>
        {
            var melee = CEntMan.System<MeleeWeaponSystem>();
            Assert.That(melee.UpdateSecondaryPress(BoundKeyState.Down), Is.True);
            Assert.That(melee.UpdateSecondaryPress(BoundKeyState.Down), Is.False);
            Assert.That(melee.UpdateSecondaryPress(BoundKeyState.Up), Is.False);
            Assert.That(melee.UpdateSecondaryPress(BoundKeyState.Down), Is.True);
            melee.UpdateSecondaryPress(BoundKeyState.Up);
        });
    }

    [TestCase("Paper", true)]
    [TestCase("WeaponCrusher", false)]
    public async Task SelfDisarmRespectsSecondaryFire(string item, bool shouldDrop)
    {
        var held = await SpawnEntity(item, ToServer(TargetCoords));
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            HandSys.TryPickupAnyHand(SPlayer, held);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(held));
        });
        await SetCombatMode(true);
        await Client.WaitPost(() =>
        {
            var heldItem = CEntMan.System<SharedHandsSystem>().GetActiveItem(CEntMan.GetEntity(Player));
            Assert.That(heldItem, Is.Not.Null);
            CEntMan.RaisePredictiveEvent(new DisarmAttackEvent(Player, TargetCoords, CEntMan.GetNetEntity(heldItem!.Value)));
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.IsHolding(SPlayer, held), Is.EqualTo(!shouldDrop));
            Assert.That(GetEvents<MartialInputEvent>(SPlayer).Count(e => e.Context.Kind == MartialInput.SelfDisarm),
                Is.EqualTo(shouldDrop ? 1 : 0));
        });
    }

    [Test]
    public async Task HugAndSelfDisarmRegisterOnce()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var held = await SpawnEntity("Crowbar", ToServer(TargetCoords));
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            HandSys.TryPickupAnyHand(SPlayer, held);
            SEntMan.EventBus.RaiseLocalEvent(target, new InteractHandEvent(SPlayer, target));
            SEntMan.EventBus.RaiseLocalEvent(target, new InteractHandEvent(SPlayer, target));
        });
        await SetCombatMode(true);
        var hug = default(SunriseCombatResolvedEvent);
        await Server.WaitPost(() =>
        {
            hug = GetEvents<SunriseCombatResolvedEvent>(SPlayer).Single();
        });
        await Client.WaitPost(() =>
        {
            var heldItem = CEntMan.System<SharedHandsSystem>().GetActiveItem(CEntMan.GetEntity(Player));
            Assert.That(heldItem, Is.Not.Null);
            CEntMan.RaisePredictiveEvent(new DisarmAttackEvent(Player, TargetCoords, CEntMan.GetNetEntity(heldItem!.Value)));
        });
        await RunTicks(5);
        await Server.WaitPost(() =>
        {
            var replay = GetEvents<SunriseCombatResolvedEvent>(SPlayer).Last();
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref replay);
        });
        await RunTicks(1);
        await Server.WaitPost(() => SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref hug));
        await Server.WaitAssertion(() =>
        {
            var inputs = GetEvents<MartialInputEvent>(SPlayer).Select(e => e.Context).ToArray();
            Assert.That(inputs.Select(i => i.Kind), Is.EqualTo(new[] { MartialInput.Hug, MartialInput.SelfDisarm }));
            Assert.That(inputs.Select(i => i.ActionId), Is.Unique);
            Assert.That(inputs[0].Target, Is.EqualTo(target));
            Assert.That(inputs[1].Target, Is.EqualTo(SPlayer));
            Assert.That(inputs[1].TargetState, Is.EqualTo(inputs[1].UserState));
            Assert.That(HandSys.IsHolding(SPlayer, held), Is.False);
            Assert.That(SEntMan.GetComponent<MartialInputComponent>(SPlayer).History, Is.EqualTo(inputs));
        });
    }

    [Test]
    public async Task PredictedSwingRegistersOnceForTwoTargets()
    {
        var first = await SpawnTarget("MobHuman");
        var second = await SpawnEntity("MobHuman", ToServer(PlayerCoords).Offset(new Vector2(0, 0.8f)));
        var secondNet = SEntMan.GetNetEntity(second);
        await SetCombatMode(true);
        await Server.WaitPost(() => SEntMan.EnsureComponent<TestListenerComponent>(SPlayer));
        await RunTicks(5);

        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(
            new HeavyAttackEvent(Player, new List<NetEntity> { first, secondNet }, TargetCoords)));
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            var result = GetEvents<SunriseCombatResolvedEvent>(SPlayer).Single();
            Assert.That(result.Wide, Is.True);
            Assert.That(result.Action, Is.EqualTo(SunriseCombatAction.UnarmedHit));
            var input = GetEvents<MartialInputEvent>(SPlayer).Single().Context;
            Assert.That(input.ActionId, Is.EqualTo(result.ActionId));
            Assert.That(input.Kind, Is.EqualTo(MartialInput.Harm));
            Assert.That(input.Trigger, Is.EqualTo(MartialTrigger.UnarmedHit));
            Assert.That(input.Source, Is.EqualTo(SPlayer));
            Assert.That(input.Target, Is.EqualTo(result.Target));
            Assert.That(input.TargetState, Is.Not.Null);
            Assert.That(input.Wide, Is.True);
            var hits = GetEvents<SunriseBeforeMeleeDamageEvent>(SPlayer).ToArray();
            Assert.That(hits.Select(h => h.Target), Is.EquivalentTo(new[] { ToServer(first), second }));
            Assert.That(hits.All(h => h.ActionId == result.ActionId), Is.True);
        });
    }

    [Test]
    public async Task ThrowingMeleeCapturesTargetStateBeforeKnockback()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var coords = ToServer(TargetCoords);
        var user = await SpawnEntity("MobHuman", coords.Offset(new Vector2(0.5f, 0)));
        var weapon = await SpawnEntity("WeaponMeleeKnockbackStick", coords);
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            HandSys.TryPickupAnyHand(user, weapon);
            SEntMan.EnsureComponent<TestListenerComponent>(user);
            var melee = SEntMan.GetComponent<MeleeWeaponComponent>(weapon);
            melee.NextAttack = TimeSpan.Zero;
            SEntMan.System<SharedMeleeWeaponSystem>().AttemptLightAttack(user, weapon, melee, target);
        });
        await Server.WaitAssertion(() =>
        {
            var action = GetEvents<MartialInputEvent>(user).Single().Context;
            Assert.That(action.TargetState?.Speed, Is.EqualTo(0f).Within(0.01f));
            Assert.That(SEntMan.System<Robust.Shared.Physics.Systems.SharedPhysicsSystem>()
                .GetMapLinearVelocity(target).Length(), Is.GreaterThan(1f));
        });
    }

    [Test]
    public async Task WeaponHitOnEnvironmentIsRecorded()
    {
        var target = ToServer(await SpawnTarget("WallSolid"));
        var coords = ToServer(TargetCoords);
        var user = await SpawnEntity("MobHuman", coords.Offset(new Vector2(0.5f, 0)));
        var weapon = await SpawnEntity("Sledgehammer", coords);
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            HandSys.TryPickupAnyHand(user, weapon);
            SEntMan.EnsureComponent<TestListenerComponent>(user);
            var melee = SEntMan.GetComponent<MeleeWeaponComponent>(weapon);
            melee.NextAttack = TimeSpan.Zero;
            SEntMan.System<SharedMeleeWeaponSystem>().AttemptLightAttack(user, weapon, melee, target);
        });
        await Server.WaitAssertion(() =>
        {
            var action = GetEvents<MartialInputEvent>(user).Single().Context;
            Assert.That(action.Kind, Is.EqualTo(MartialInput.WeaponHit));
            Assert.That(action.Target, Is.EqualTo(target));
            Assert.That(action.TargetState, Is.Not.Null);
        });
    }

    [Test]
    public async Task ExecutionHitIsExcludedFromMartialInput()
    {
        var target = ToServer(await SpawnTarget("MobHuman"));
        var coords = ToServer(TargetCoords);
        var user = await SpawnEntity("MobHuman", coords.Offset(new Vector2(0.5f, 0)));
        var weapon = await SpawnEntity("KitchenKnife", coords);
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(user, true);
            HandSys.TryPickupAnyHand(user, weapon);
            SEntMan.EnsureComponent<TestListenerComponent>(user);
            var melee = SEntMan.GetComponent<MeleeWeaponComponent>(weapon);
            melee.NextAttack = TimeSpan.Zero;
            SEntMan.GetComponent<ExecutionComponent>(weapon).Executing = true;
            SEntMan.System<SharedMeleeWeaponSystem>().AttemptLightAttack(user, weapon, melee, target);
        });
        await Server.WaitAssertion(() => AssertEvent<MartialInputEvent>(user, count: 0));
    }

    [Test]
    public async Task CustomHugMessageStillRegistersHug()
    {
        var user = await SpawnEntity("MobHuman", ToServer(TargetCoords));
        var target = await SpawnEntity("SunriseReviewCustomHug", ToServer(TargetCoords).Offset(Vector2.UnitX));
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TestListenerComponent>(user);
            SEntMan.EventBus.RaiseLocalEvent(target, new InteractHandEvent(user, target));
        });
        await Server.WaitAssertion(() =>
            Assert.That(GetEvents<MartialInputEvent>(user).Single().Context.Kind, Is.EqualTo(MartialInput.Hug)));
    }

    [Test]
    public async Task UnarmedHitOnEnvironmentDoesNotRegisterHarm()
    {
        var target = ToServer(await SpawnTarget("WallSolid"));
        await SetCombatMode(true);
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TestListenerComponent>(SPlayer);
            var melee = SEntMan.GetComponent<MeleeWeaponComponent>(SPlayer);
            melee.NextAttack = TimeSpan.Zero;
            SEntMan.System<SharedMeleeWeaponSystem>().AttemptLightAttack(SPlayer, SPlayer, melee, target);
        });
        await Server.WaitAssertion(() => AssertEvent<MartialInputEvent>(SPlayer, count: 0));
    }
}
