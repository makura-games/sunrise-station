using System.Linq;
using Content.Shared._Sunrise.CollectiveMind;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.CollectiveMind;

[TestFixture]
public sealed class CollectiveMindSyncTest
{
    /// <summary>
    /// Проверяет сетевую репликацию каналов CollectiveMind с сервера на клиент.
    /// </summary>
    [Test]
    public async Task MindsReplicateFromServerToClient()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var system = server.System<SharedCollectiveMindSystem>();
        EntityUid uid = default;

        try
        {
            await server.WaitPost(() =>
            {
                uid = em.SpawnEntity("MobHuman", map.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player!, uid);
                system.AddMind(uid, "BloodCult");
                system.AddMind(uid, "FleshCult");
            });
            await Check(["BloodCult", "FleshCult"]);

            await server.WaitPost(() => system.RemoveMind(uid, "BloodCult"));
            await Check(["FleshCult"]);

            await server.WaitPost(() => system.SetMinds(uid, ["Zombie", "Zombie"]));
            await Check(["Zombie"]);

            await server.WaitPost(() => system.SetMinds(uid, []));
            await Check([]);
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
                if (uid != default && em.EntityExists(uid))
                    em.DeleteEntity(uid);
            });
        }

        await pair.CleanReturnAsync();

        async Task Check(string[] expected)
        {
            await pair.RunTicksSync(5);
            await pair.SyncTicks(targetDelta: 1);
            await server.WaitAssertion(() =>
                Assert.That(em.GetComponent<CollectiveMindComponent>(uid).Minds.Select(id => id.Id), Is.EqualTo(expected)));
            await pair.Client.WaitAssertion(() =>
            {
                var clientUid = pair.Client.EntMan.GetEntity(em.GetNetEntity(uid));
                Assert.That(pair.Client.EntMan.GetComponent<CollectiveMindComponent>(clientUid).Minds.Select(id => id.Id),
                    Is.EqualTo(expected));
            });
        }
    }
}
