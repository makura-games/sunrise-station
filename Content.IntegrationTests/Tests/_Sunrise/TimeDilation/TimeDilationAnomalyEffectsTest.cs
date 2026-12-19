using System;
using System.Numerics;
using Content.Server.Physics.Components;
using Content.Server.Radiation.Components;
using Content.Server.Radiation.Systems;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.TimeDilation;

[TestFixture]
public sealed class TimeDilationAnomalyEffectsTest
{
    [Test]
    public async Task FreezingTheSourceStopsRadiationWithoutSpendingItsWalkCooldown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var dilation = server.System<SharedTimeDilationSystem>();
        var radiation = server.System<RadiationSystem>();
        var config = server.ResolveDependency<IConfigurationManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        EntityUid source = default, modifier = default, receiver = default;
        TimeSpan remaining = default;
        var originalInterval = radiation.GridcastUpdateRate;

        try
        {
            await server.WaitPost(() =>
            {
                config.SetCVar(CCVars.RadiationGridcastUpdateRate, 0.1f);
                source = entities.SpawnEntity("AnomalyGravity", map.GridCoords);
                radiation.SetIntensity(source, 5f);
                modifier = entities.SpawnEntity(null, map.GridCoords);
                receiver = entities.SpawnEntity(null, map.GridCoords.Offset(Vector2.UnitX));
                radiation.SetCanReceive(receiver, true);
            });

            await pair.RunSeconds(0.25f);
            await server.WaitAssertion(() =>
                Assert.That(entities.GetComponent<RadiationReceiverComponent>(receiver).CurrentRadiation, Is.Positive));

            await server.WaitPost(() =>
            {
                remaining = entities.GetComponent<RandomWalkComponent>(source).NextStepTime - timing.CurTime;
                dilation.Apply(source, modifier, timing.CurTime + TimeSpan.FromSeconds(2), new(1f, 1f, 1f, 0f));
            });

            await pair.RunSeconds(0.5f);
            await server.WaitAssertion(() =>
            {
                Assert.That(entities.GetComponent<RadiationReceiverComponent>(receiver).CurrentRadiation, Is.Zero);
                var afterFreeze = entities.GetComponent<RandomWalkComponent>(source).NextStepTime - timing.CurTime;
                Assert.That(afterFreeze.TotalSeconds, Is.EqualTo(remaining.TotalSeconds).Within(timing.TickPeriod.TotalSeconds));
            });

            await server.WaitPost(() => dilation.RemoveSource(source, modifier));
            await pair.RunSeconds(0.25f);
            await server.WaitAssertion(() =>
            {
                Assert.That(entities.GetComponent<RadiationReceiverComponent>(receiver).CurrentRadiation, Is.Positive);
                Assert.That(entities.GetComponent<RandomWalkComponent>(source).NextStepTime - timing.CurTime, Is.LessThan(remaining));
            });
        }
        finally
        {
            await server.WaitPost(() => config.SetCVar(CCVars.RadiationGridcastUpdateRate, originalInterval));
        }

        await pair.CleanReturnAsync();
    }
}
