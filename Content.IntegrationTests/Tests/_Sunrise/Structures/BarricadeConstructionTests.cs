using Content.IntegrationTests.Tests.Interaction;
using Robust.Client.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Structures;

public sealed class BarricadeConstructionTests : InteractionTest
{
    [Test]
    public async Task SteelBarricadeHasTwoFramesAndNeedsWelding()
    {
        await StartConstruction("BarricadeSteel");
        await InteractUsing(Steel, 2);
        ClientAssertPrototype("BarricadeSteelFrame", Target);
        await AssertFrameState("craft_0");

        await InteractUsing(Steel, 1);
        ClientAssertPrototype("BarricadeSteelFrame", Target);
        await AssertFrameState("craft_0_1");

        await InteractUsing(Weld);
        ClientAssertPrototype("BarricadeSteel", Target);
    }

    private async Task AssertFrameState(string expected)
    {
        await Client.WaitAssertion(() =>
        {
            var entity = CEntMan.GetEntity(Target!.Value);
            var sprite = CEntMan.GetComponent<SpriteComponent>(entity);
            var state = CEntMan.System<SpriteSystem>().LayerGetRsiState((entity, sprite), 0);
            Assert.That(state.Name, Is.EqualTo(expected));
        });
    }
}
