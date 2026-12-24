using Content.IntegrationTests.Fixtures;
using Content.Shared._Sunrise.Xenobiology;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.Xenobiology;

[TestFixture]
public sealed class SlimeProcessorVisualTest : GameTest
{
    [Test]
    public async Task ScreenTracksProcessingLifecycle()
    {
        var server = Pair.Server;
        var appearance = server.System<SharedAppearanceSystem>();

        await server.WaitAssertion(() =>
        {
            var processor = server.EntMan.SpawnEntity("SunriseSlimeProcessor", MapCoordinates.Nullspace);
            server.EntMan.AddComponent<ActiveSlimeProcessorComponent>(processor);

            Assert.That(appearance.TryGetData(processor, SlimeProcessorVisuals.Processing, out bool processing), Is.True);
            Assert.That(processing, Is.True);

            server.EntMan.RemoveComponent<ActiveSlimeProcessorComponent>(processor);

            Assert.That(appearance.TryGetData(processor, SlimeProcessorVisuals.Processing, out processing), Is.True);
            Assert.That(processing, Is.False);
        });
    }
}
