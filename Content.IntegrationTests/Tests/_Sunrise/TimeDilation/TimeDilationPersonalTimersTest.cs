using System;
using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.TimeDilation;

[TestFixture]
public sealed class TimeDilationPersonalTimersTest
{
    private static readonly EntProtoId Flash = "StatusEffectFlashed";

    [Test]
    public async Task PersonalTimersKeepTheirProgressWhenTheFieldDisappears()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var timing = server.ResolveDependency<IGameTiming>();
        var actions = server.System<SharedActionsSystem>();
        var statuses = server.System<StatusEffectsSystem>();
        var duration = TimeSpan.FromSeconds(0.55);
        EntityUid fieldUid = default, body = default, action = default, gun = default;
        var addedAction = false;
        var addedStatus = false;

        await server.WaitPost(() =>
        {
            fieldUid = entities.SpawnEntity(null, map.GridCoords);
            var field = entities.AddComponent<TimeDilationFieldComponent>(fieldUid);
            field.Radius = 3f;
            field.MovementSpeedMultiplier = 0.1f;
            field.ProjectileSpeedMultiplier = 0f;
            field.ProcessSpeedMultiplier = 0f;

            body = entities.SpawnEntity("MobHuman", map.GridCoords.Offset(Vector2.UnitX * 0.6f));
            action = entities.SpawnEntity(null, map.GridCoords);
            var actionComp = entities.AddComponent<ActionComponent>(action);
            addedAction = actions.AddActionDirect(body, (action, actionComp));
            actions.SetCooldown((action, actionComp), duration);
            addedStatus = statuses.TryAddStatusEffectDuration(body, Flash, duration);
            server.System<FlammableSystem>().AdjustFireStacks(body, -3f);

            gun = entities.SpawnEntity("WeaponRifleLecter", map.GridCoords.Offset(Vector2.UnitY * 0.6f));
            server.System<GunSystem>().CycleFire(gun, entities.GetComponent<GunComponent>(gun));
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(addedAction, Is.True);
            Assert.That(addedStatus, Is.True);
            Assert.That(entities.GetComponent<GunComponent>(gun).NextFire, Is.GreaterThan(timing.CurTime));
        });

        await pair.RunSeconds(1.05f);
        await server.WaitAssertion(() =>
        {
            var actionComp = entities.GetComponent<ActionComponent>(action);
            Assert.That(actions.IsCooldownActive(actionComp), Is.True);
            Assert.That(actionComp.Cooldown!.Value.End - actionComp.Cooldown.Value.Start, Is.EqualTo(duration));
            Assert.That(statuses.TryGetTime(body, Flash, out var time), Is.True);
            Assert.That(time.EndEffectTime - time.StartEffectTime, Is.EqualTo(duration));
            Assert.That(entities.GetComponent<GunComponent>(gun).NextFire, Is.GreaterThan(timing.CurTime));
            Assert.That(entities.GetComponent<FlammableComponent>(body).FireStacks, Is.EqualTo(-3f));
        });

        await server.WaitPost(() => entities.DeleteEntity(fieldUid));
        await pair.RunSeconds(0.58f);
        await server.WaitAssertion(() =>
        {
            Assert.That(actions.IsCooldownActive(entities.GetComponent<ActionComponent>(action)), Is.False);
            Assert.That(statuses.TryGetStatusEffect(body, Flash, out _), Is.False);
            Assert.That(entities.GetComponent<GunComponent>(gun).NextFire, Is.LessThanOrEqualTo(timing.CurTime));
        });

        await pair.CleanReturnAsync();
    }
}
