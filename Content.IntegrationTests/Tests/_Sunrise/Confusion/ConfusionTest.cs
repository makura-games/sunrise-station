using System;
using System.Numerics;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.StatusEffectNew;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Confusion;

[TestFixture]
public sealed class ConfusionTest
{
    [Test]
    public async Task ConfusionRedirectsMovementInputAndStopsAfterRemoval()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var mover = server.System<SharedMoverController>();
        var status = server.System<StatusEffectsSystem>();
        EntityUid target = default;
        var redirected = false;

        await server.WaitPost(() =>
        {
            target = entities.SpawnEntity("MobHuman", map.GridCoords);
            status.TryAddStatusEffectDuration(target, "StatusEffectConfusion", TimeSpan.FromSeconds(60));
            mover.SetVelocityDirection((target, entities.GetComponent<InputMoverComponent>(target)),
                Direction.North,
                0,
                true);
        });

        for (var i = 0; i < 12; i++)
        {
            await pair.RunTicksSync(10);
            await server.WaitAssertion(() =>
            {
                var wish = mover.GetWishDir(target);
                Assert.That(wish.Length(), Is.GreaterThan(0));
                redirected |= Math.Abs(wish.X) > 0.01f || wish.Y < 0;
            });
        }

        Assert.That(redirected,
            Is.True,
            "Confusion must redirect intended movement, rather than push the body sideways.");

        await server.WaitPost(() => status.TryRemoveStatusEffect(target, "StatusEffectConfusion"));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var wish = Vector2.Normalize(mover.GetWishDir(target));
            Assert.That(wish.X, Is.Zero.Within(0.001f));
            Assert.That(wish.Y, Is.EqualTo(1f).Within(0.001f));
        });
        await server.WaitPost(() => entities.DeleteEntity(target));
        await pair.CleanReturnAsync();
    }
}
