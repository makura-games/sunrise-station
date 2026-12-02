using Content.Shared._Sunrise.VentCraw;
using Content.Shared.Eye;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.VentCraw;

[TestFixture]
public sealed class VentCrawVisibilityTest
{
    [Test]
    public async Task SubfloorMaskFollowsTubeState()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid crawler = default;
        await server.WaitPost(() =>
        {
            crawler = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<VentCrawlerComponent>(crawler);
        });
        for (var i = 0; i < 20; i++)
        {
            await server.WaitPost(() => em.GetComponent<VentCrawlerComponent>(crawler).InTube = true);
            await server.WaitAssertion(() =>
            {
                var ev = new GetVisMaskEvent { Entity = crawler, VisibilityMask = (int) VisibilityFlags.Normal };
                em.EventBus.RaiseLocalEvent(crawler, ref ev);
                Assert.That(ev.VisibilityMask & (int) VisibilityFlags.Subfloor, Is.Not.Zero);
            });
            await server.WaitPost(() => em.GetComponent<VentCrawlerComponent>(crawler).InTube = false);
            await server.WaitAssertion(() =>
            {
                var ev = new GetVisMaskEvent { Entity = crawler, VisibilityMask = (int) VisibilityFlags.Normal };
                em.EventBus.RaiseLocalEvent(crawler, ref ev);
                Assert.That(ev.VisibilityMask & (int) VisibilityFlags.Subfloor, Is.Zero);
                var otherSource = new GetVisMaskEvent { Entity = crawler, VisibilityMask = (int) VisibilityFlags.Subfloor };
                em.EventBus.RaiseLocalEvent(crawler, ref otherSource);
                Assert.That(otherSource.VisibilityMask & (int) VisibilityFlags.Subfloor, Is.Not.Zero);
            });
        }
        await server.WaitPost(() => em.RemoveComponent<VentCrawlerComponent>(crawler));
        await pair.CleanReturnAsync();
    }
}
