using Content.Server._Sunrise.VentCraw;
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
        var visibility = server.System<VentCrawVisibilitySystem>();
        var map = await pair.CreateTestMap();
        EntityUid crawler = default;
        VentCrawlerComponent comp = default!;

        await server.WaitPost(() =>
        {
            crawler = em.SpawnEntity("MobHuman", map.GridCoords);
            comp = em.EnsureComponent<VentCrawlerComponent>(crawler);
            visibility.SetInTube((crawler, comp), true);
        });

        await server.WaitAssertion(() =>
        {
            var ev = new GetVisMaskEvent { Entity = crawler, VisibilityMask = (int) VisibilityFlags.Normal };
            em.EventBus.RaiseLocalEvent(crawler, ref ev);
            Assert.That(ev.VisibilityMask & (int) VisibilityFlags.Subfloor, Is.Not.Zero);
        });

        await server.WaitPost(() => visibility.SetInTube((crawler, comp), false));

        await server.WaitAssertion(() =>
        {
            var ev = new GetVisMaskEvent { Entity = crawler, VisibilityMask = (int) VisibilityFlags.Normal };
            em.EventBus.RaiseLocalEvent(crawler, ref ev);
            Assert.That(ev.VisibilityMask & (int) VisibilityFlags.Subfloor, Is.Zero);

            var otherSource = new GetVisMaskEvent { Entity = crawler, VisibilityMask = (int) VisibilityFlags.Subfloor };
            em.EventBus.RaiseLocalEvent(crawler, ref otherSource);
            Assert.That(otherSource.VisibilityMask & (int) VisibilityFlags.Subfloor, Is.Not.Zero);
        });

        // Снятие компонента должно также сбрасывать состояние маски.
        await server.WaitPost(() =>
        {
            visibility.SetInTube((crawler, comp), true);
            em.RemoveComponent<VentCrawlerComponent>(crawler);
        });

        await server.WaitAssertion(() =>
        {
            var ev = new GetVisMaskEvent { Entity = crawler, VisibilityMask = (int) VisibilityFlags.Normal };
            em.EventBus.RaiseLocalEvent(crawler, ref ev);
            Assert.That(ev.VisibilityMask & (int) VisibilityFlags.Subfloor, Is.Zero);
        });

        await pair.CleanReturnAsync();
    }
}
