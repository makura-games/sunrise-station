using System;
using System.Numerics;
using Content.Client._Sunrise.Effects;
using Content.Shared._Sunrise.Effects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using IGameTiming = Robust.Shared.Timing.IGameTiming;

namespace Content.IntegrationTests.Tests._Sunrise.Effects;

[TestFixture]
public sealed class ExpandingWaveVisualTest
{
    /// <summary>Проверяет передачу параметров управляемой волны и удержание клиентского кольца в границах сервера.</summary>
    [Test]
    public async Task ControlledWaveReplicatesSpeedAndClampsPredictionToServerBound()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var waves = server.System<SharedSunriseExpandingWaveSystem>();
        var map = await pair.CreateTestMap();
        var originalBody = pair.Player!.AttachedEntity;
        var waveId = 0u;
        (float Radius, float Speed, bool Controlled)? received = null;
        var minRadiusDuringUpdates = float.MaxValue;
        var maxDeviationDuringUpdates = 0f;
        var radiusAfterLoss = 0f;
        var snapshotRadius = 0f;
        var lastBound = 0f;

        try
        {
            await server.WaitPost(() =>
            {
                var observer = em.SpawnEntity("MobHuman", map.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player, observer);
                waveId = waves.SpawnWave(map.MapId, map.MapCoords.Position, 0, 100, 10,
                    new SunriseWaveVisualProfile(), trackWaveId: true, controlled: true);
                waves.UpdateProgress(waveId, map.MapId, 0, 2.5f);
            });

            // Ожидаем доставки события запуска и первого обновления прогресса на клиент.
            await pair.RunTicksSync(10);

            await client.WaitAssertion(() =>
            {
                received = client.ResolveDependency<IOverlayManager>()
                    .GetOverlay<SunriseExpandingWaveOverlay>().GetWaveState(waveId);
                Assert.That(received, Is.Not.Null);
                Assert.That(received!.Value.Controlled, Is.True);
                Assert.That(received.Value.Speed, Is.EqualTo(10).Within(0.001f));
            });

            await client.WaitPost(() =>
            {
                var start = new SunriseExpandingWaveEvent(waveId, map.MapId, Vector2.Zero, 0, 100,
                    received!.Value.Speed, 3, 1, Color.White, Color.Cyan, Color.Blue, controlled: true);
                var overlay = new SunriseExpandingWaveOverlay();
                var snapshot = new SunriseExpandingWaveOverlay();
                try
                {
                    overlay.AddWave(start);
                    var timestamp = client.ResolveDependency<IGameTiming>().CurTime;
                    var sequence = 1u;
                    const float dt = 1f / 60;
                    var lastRadius = 0f;

                    // Кадры идут 60 Гц, сервер подтверждает фронт раз в шесть кадров.
                    for (var frame = 0; frame < 60; frame++)
                    {
                        if (frame % 6 == 0)
                        {
                            var radius = frame * dt * start.Speed;
                            lastBound = radius + start.Speed * 0.25f;
                            overlay.ApplyProgress(new SunriseExpandingWaveProgressEvent(start.WaveId, start.MapId,
                                sequence++, radius, lastBound, timestamp + TimeSpan.FromSeconds(frame * dt)));
                        }

                        overlay.UpdateWaves(dt);
                        var actual = overlay.GetWaveState(start.WaveId)!.Value.Radius;
                        if (actual < lastRadius)
                            minRadiusDuringUpdates = Math.Min(minRadiusDuringUpdates, actual - lastRadius);
                        var expected = (frame + 1) * dt * start.Speed;
                        maxDeviationDuringUpdates = Math.Max(maxDeviationDuringUpdates, MathF.Abs(actual - expected));
                        lastRadius = actual;
                    }

                    // При потере пакетов прогноз не выходит за подтверждённую границу сервера.
                    for (var frame = 0; frame < 120; frame++)
                        overlay.UpdateWaves(dt);
                    radiusAfterLoss = overlay.GetWaveState(start.WaveId)!.Value.Radius;

                    snapshot.AddWave(start);
                    snapshot.ApplyProgress(new SunriseExpandingWaveProgressEvent(start.WaveId, start.MapId,
                        1, 8, 10.5f, timestamp));
                    snapshotRadius = snapshot.GetWaveState(start.WaveId)!.Value.Radius;
                }
                finally
                {
                    overlay.DisposeShaders();
                    snapshot.DisposeShaders();
                }
            });

            await client.WaitAssertion(() =>
            {
                Assert.That(minRadiusDuringUpdates, Is.EqualTo(float.MaxValue));
                Assert.That(maxDeviationDuringUpdates, Is.LessThanOrEqualTo(0.25f));
                Assert.That(radiusAfterLoss, Is.LessThanOrEqualTo(lastBound + 0.001f));
                Assert.That(snapshotRadius, Is.EqualTo(8));
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                waves.StopWave(waveId);
                server.PlayerMan.SetAttachedEntity(pair.Player,
                    originalBody is { } uid && em.EntityExists(uid) ? uid : null);
            });
        }

        await pair.CleanReturnAsync();
    }
}
