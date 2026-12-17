using System.Linq;
using Content.Client._Sunrise.Effects;
using Robust.Shared;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Effects;

[TestFixture]
public sealed class ShockWavePlaybackTest
{
    [Test]
    public async Task ShockWaveStartsAtZeroOnlyOnFreshPvsArrival()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var (server, client) = pair;
        var entities = server.EntMan;
        var playback = client.System<SunriseShockWaveSystem>();
        var nearby = await pair.CreateTestMap();
        var remote = await pair.CreateTestMap();
        var originalBody = pair.Player!.AttachedEntity;
        EntityUid observer = default;
        NetEntity fresh = default, late = default;
        var pvsEnabled = server.CfgMan.GetCVar(CVars.NetPVS);

        try
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(CVars.NetPVS, true);
                observer = entities.SpawnEntity("MobHuman", nearby.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player, observer);
            });
            await pair.RunTicksSync(5);

            await server.WaitPost(() =>
            {
                fresh = entities.GetNetEntity(entities.SpawnEntity("SunriseClockworkHeartShockWave", nearby.GridCoords));
                late = entities.GetNetEntity(entities.SpawnEntity("SunriseClockworkAwakeningShockWave", remote.GridCoords));
            });

            var received = false;
            for (var i = 0; i < 10 && !received; i++)
            {
                await pair.RunTicksSync(1);
                await client.WaitPost(() =>
                {
                    if (client.EntMan.TryGetEntity(fresh, out _))
                        playback.FrameUpdate(0f);
                });
                await client.WaitAssertion(() =>
                {
                    if (!client.EntMan.TryGetEntity(fresh, out var uid))
                        return;

                    Assert.That(playback.HasLocalWave(uid.Value), Is.True);
                    var coordinates = client.EntMan.GetComponent<TransformComponent>(uid.Value).Coordinates;
                    Assert.That(playback.LocalWaves.Single(wave => wave.Coordinates.Equals(coordinates)).Elapsed, Is.Zero);
                    received = true;
                });
            }

            await client.WaitAssertion(() => Assert.That(received, Is.True));
            await pair.RunSeconds(0.18f);
            await client.WaitAssertion(() => Assert.That(client.EntMan.TryGetEntity(late, out _), Is.False));

            await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(observer, remote.GridCoords));
            await pair.RunTicksSync(4);
            await client.WaitAssertion(() =>
            {
                Assert.That(client.EntMan.TryGetEntity(late, out var uid), Is.True);
                Assert.That(playback.HasLocalWave(uid!.Value), Is.False);
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.PlayerMan.SetAttachedEntity(pair.Player,
                    originalBody is { } uid && entities.EntityExists(uid) ? uid : null);
                server.CfgMan.SetCVar(CVars.NetPVS, pvsEnabled);
            });
        }

        await pair.CleanReturnAsync();
    }
}
