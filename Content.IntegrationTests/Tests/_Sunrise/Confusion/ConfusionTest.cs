using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Shared._Sunrise.Confusion;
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
        var turns = new HashSet<int>();
        var nextStep = TimeSpan.Zero;
        int? previous = null;

        await server.WaitPost(() =>
        {
            target = entities.SpawnEntity("MobHuman", map.GridCoords);
            status.TryAddStatusEffectDuration(target, "StatusEffectConfusion", TimeSpan.FromSeconds(60));
            mover.SetVelocityDirection((target, entities.GetComponent<InputMoverComponent>(target)),
                Direction.North,
                0,
                true);
        });

        // Наблюдаем за сменами направления в течение 8 секунд (240 тиков), чтобы набрать переходы углов.
        for (var i = 0; i < 120; i++)
        {
            await pair.RunTicksSync(2);
            await server.WaitAssertion(() =>
            {
                var wish = mover.GetWishDir(target);
                Assert.That(wish.Length(), Is.GreaterThan(0));
                var step = entities.GetComponent<ConfusedComponent>(target).NextDirectionChange;
                if (step == nextStep)
                    return;

                nextStep = step;
                var direction = (int) Math.Round(Math.Atan2(wish.Y, wish.X) * 4 / Math.PI);
                if (previous is { } last)
                    turns.Add((direction - last + 8) % 8);
                previous = direction;
            });
        }

        await server.WaitAssertion(() =>
        {
            // При линейном изменении зерна каждый шаг поворачивал на один из двух соседних углов.
            Assert.That(turns.Count, Is.GreaterThan(2), "Held input must not produce a regular circle.");
        });

        await server.WaitPost(() => status.TryRemoveStatusEffect(target, "StatusEffectConfusion"));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var wish = Vector2.Normalize(mover.GetWishDir(target));
            Assert.That(wish.X, Is.Zero.Within(0.001f));
            Assert.That(wish.Y, Is.EqualTo(1f).Within(0.001f));
        });

        await pair.CleanReturnAsync();
    }
}
