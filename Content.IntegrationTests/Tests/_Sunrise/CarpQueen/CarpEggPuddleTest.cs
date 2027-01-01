using Content.IntegrationTests.Fixtures;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._Sunrise.CarpQueen;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.CarpQueen;

public sealed class CarpEggPuddleTest : GameTest
{
    private static readonly ProtoId<ReagentPrototype> Water = "Water";

    [TestCase(1)]
    [TestCase(15)]
    public async Task EggReactsToPuddleVolumeImmediately(int removed)
    {
        var map = await Pair.CreateTestMap();
        var puddles = Server.System<PuddleSystem>();
        var solutions = Server.System<SharedSolutionContainerSystem>();

        // Все изменения происходят без продвижения игрового времени, чтобы исключить проверку по таймеру.
        await Server.WaitAssertion(() =>
        {
            Assert.That(puddles.TrySpillAt(map.Tile, new Solution(Water, 10), out var puddle), Is.True);
            var position = SEntMan.GetComponent<TransformComponent>(puddle).Coordinates;
            var uid = SEntMan.SpawnEntity("MobCarpEgg", position);
            var egg = SEntMan.GetComponent<CarpEggComponent>(uid);
            Assert.That(egg.Eligible, Is.False);

            Assert.That(puddles.TryAddSolution(puddle, new Solution(Water, 5)), Is.True);
            Assert.That(puddles.CurrentVolume(puddle), Is.EqualTo(FixedPoint2.New(15)));
            Assert.That(egg.Eligible, Is.True);

            var solution = SEntMan.GetComponent<PuddleComponent>(puddle).Solution;
            Assert.That(solution, Is.Not.Null);
            solutions.SplitSolution(solution!.Value, FixedPoint2.New(removed));
            Assert.That(egg.Eligible, Is.False);
        });
    }
}
