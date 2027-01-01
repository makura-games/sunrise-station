using System.Linq;
using Content.Client._Sunrise;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;
using ServerNetTexturesManager = Content.Server._Sunrise.NetTexturesManager;

namespace Content.IntegrationTests.Tests._Sunrise;

[TestFixture]
public sealed class NetTexturesDiskCacheIntegrationTest
{
    private const string TestLobbyRsiPath = "/NetTextures/Lobby/Animations/red_skull.rsi";

    [Test]
    public async Task StaticLobbyRsi_CachesToUserData_EvictsOnRoundEntry_AndReloadsFromDisk()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Dirty = true,
        });

        var server = pair.Server;
        var client = pair.Client;
        var clientNetTextures = client.ResolveDependency<NetTexturesManager>();
        var clientResources = client.ResolveDependency<IResourceManager>();
        var serverNetTextures = server.ResolveDependency<ServerNetTexturesManager>();

        await client.WaitPost(() =>
        {
            clientNetTextures.EnsureResource(TestLobbyRsiPath);
        });

        var loaded = false;
        for (var i = 0; i < 60 && !loaded; i++)
        {
            await pair.RunTicksSync(2);
            await Task.Delay(25);
            await client.WaitPost(() =>
            {
                loaded = clientNetTextures.EnsureResource(TestLobbyRsiPath) &&
                         clientNetTextures.TryGetAnimationState(TestLobbyRsiPath, "animation", out var state) &&
                         state != null;
            });
        }

        Assert.That(loaded, Is.True, "Lobby RSI should load from server into client NetTexturesManager.");
        var requestsAfterFirstLoad = clientNetTextures.NetworkRequestsSent;
        Assert.That(requestsAfterFirstLoad, Is.EqualTo(1), "Initial load should perform a single network request.");

        await client.WaitAssertion(() =>
        {
            var indexPath = new ResPath("/NetTexturesCache/index.tsv");
            var blobsDir = new ResPath("/NetTexturesCache/blobs");
            Assert.That(clientResources.UserData.Exists(indexPath), Is.True, "Disk cache index should exist in UserData.");

            var blobs = clientResources.UserData.DirectoryEntries(blobsDir)
                .Where(name => name.EndsWith(".bin", StringComparison.Ordinal))
                .ToList();
            Assert.That(blobs.Count, Is.GreaterThanOrEqualTo(2), "RSI meta.json and animation.png blobs should be persisted.");
        });

        await client.WaitPost(() =>
        {
            clientNetTextures.EvictLobbyResources();
        });

        await client.WaitAssertion(() =>
        {
            Assert.That(clientNetTextures.TryGetAnimationState(TestLobbyRsiPath, "animation", out _), Is.False,
                "Lobby RSI should be evicted from memory on round entry.");
        });

        await server.WaitPost(() =>
        {
            serverNetTextures.RegisterDynamicResource("/NetTextures/Messenger/test_photo.png", [1, 2, 3, 4]);
            serverNetTextures.ClearRoundCaches();
        });

        var reloadedFromDisk = false;
        for (var i = 0; i < 40 && !reloadedFromDisk; i++)
        {
            await client.WaitPost(() =>
            {
                reloadedFromDisk = clientNetTextures.EnsureResource(TestLobbyRsiPath) &&
                                   clientNetTextures.TryGetAnimationState(TestLobbyRsiPath, "animation", out var state) &&
                                   state != null;
            });

            if (reloadedFromDisk)
                break;

            await pair.RunTicksSync(2);
            await Task.Delay(20);
        }

        Assert.That(reloadedFromDisk, Is.True, "Evicted lobby RSI should reload cleanly from UserData disk cache.");
        Assert.That(clientNetTextures.NetworkRequestsSent, Is.EqualTo(requestsAfterFirstLoad),
            "Reloading evicted lobby RSI from UserData disk cache must not send any network requests.");

        await pair.CleanReturnAsync();
    }
}
