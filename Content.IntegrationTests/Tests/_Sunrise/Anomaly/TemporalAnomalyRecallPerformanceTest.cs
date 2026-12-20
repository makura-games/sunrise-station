using System;
using System.Diagnostics;
using System.Numerics;
using Content.Server._Sunrise.Anomaly;
using Content.Shared._Sunrise.TimeDilation;
using Robust.Shared.GameObjects;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._Sunrise.Anomaly;

[TestFixture]
public sealed class TemporalAnomalyRecallPerformanceTest
{
    [Test]
    [Explicit("Микробенчмарк перехвата 2500 сущностей и аллокаций")]
    public async Task StationSizedRecallKeepsStationaryStructureState()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var recall = server.System<TemporalAnomalySystem>();
        const int count = 2500;
        var targets = new EntityUid[count];
        var positions = new Vector2[count];
        long captureBytes = 0, updateBytes = 0, restoreBytes = 0;
        double captureMs = 0, updateMs = 0, restoreMs = 0;

        await server.WaitPost(() =>
        {
            for (var i = 0; i < count; i++)
            {
                positions[i] = new Vector2(i % 50 - 24.5f, i / 50 - 24.5f);
                targets[i] = entities.SpawnEntity("WallSolid", map.GridCoords.Offset(positions[i]));
            }

            // Фоновые сущности вне радиуса волны моделируют остальную станцию при стационарном обновлении.
            const int backgroundCount = 10000;
            for (var i = 0; i < backgroundCount; i++)
            {
                var offset = new Vector2(55f + i % 100, i / 100 - 50f);
                entities.SpawnEntity("WallSolid", map.GridCoords.Offset(offset));
            }

            var wave = entities.SpawnEntity("SunriseTemporalAnomalyAftermath", map.GridCoords);
            var field = entities.GetComponent<TimeDilationFieldComponent>(wave);
            field.ExpansionSpeed = 0f;
            server.System<SharedTimeDilationSystem>().SetFieldRadius((wave, field), 40f);

            var watch = Stopwatch.StartNew();
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            recall.Update(1f / 30f);
            captureMs = watch.Elapsed.TotalMilliseconds;
            captureBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;

            watch.Restart();
            allocated = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 60; i++)
            {
                recall.Update(1f / 30f);
            }

            updateMs = watch.Elapsed.TotalMilliseconds / 60;
            updateBytes = (GC.GetAllocatedBytesForCurrentThread() - allocated) / 60;

            watch.Restart();
            allocated = GC.GetAllocatedBytesForCurrentThread();
            var finish = new TimedDespawnEvent();
            entities.EventBus.RaiseLocalEvent(wave, ref finish);
            restoreMs = watch.Elapsed.TotalMilliseconds;
            restoreBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        });

        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < count; i++)
            {
                Assert.That(entities.GetComponent<TransformComponent>(targets[i]).Coordinates.Position,
                    Is.EqualTo(positions[i]));
            }
        });

        await server.WaitPost(() => entities.DeleteEntity(map.MapUid));
        TestContext.Out.WriteLine($"Recall {count} structures: capture {captureMs:F3} ms / {captureBytes} B; " +
                                  $"steady update {updateMs:F3} ms / {updateBytes} B; restore {restoreMs:F3} ms / {restoreBytes} B.");
        await pair.CleanReturnAsync();
    }
}
