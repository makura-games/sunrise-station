using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.Footprints;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._Sunrise.Footprints;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Forensics.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._Sunrise.Footprints;

/// <summary>
/// Все следы тайла живут в одной сущности и не теряют кровь и ДНК.
/// </summary>
[TestOf(typeof(FootprintSystem))]
public sealed class FootprintTileTest : GameTest
{
    private const string Emitter = "SunriseFootprintTestEmitter";
    private const string Mop = "SunriseFootprintTestMop";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Emitter}
  components:
  - type: Sprite
  - type: Physics
    bodyType: KinematicController
  - type: MovementIgnoreGravity
  - type: FootprintEmitter
    walkStepInterval: 0.15

- type: entity
  id: {Mop}
  components:
  - type: Absorbent
    pickupAmount: 5
    useAbsorberSolution: true
  - type: Solution
    id: absorbed
    solution:
      maxVol: 100
      reagents:
      - ReagentId: Water
        Quantity: 50
";

    private EntityUid _emitter;

    private async Task Setup()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitPost(() =>
        {
            Server.System<SharedMapSystem>()
                .SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            _emitter = SEntMan.SpawnEntity(Emitter, map.GridCoords.Offset(new Vector2(0.05f, 0.5f)));
        });
    }

    private void Soak(string dna, float amount, string reagent = "Blood")
    {
        var solutions = Server.System<SharedSolutionContainerSystem>();
        var emitter = SEntMan.GetComponent<FootprintEmitterComponent>(_emitter);
        Assert.That(solutions.TryGetSolution(_emitter, emitter.FootsSolutionName, out var feet), Is.True);
        var data = new List<ReagentData> { new DnaData { DNA = dna } };
        solutions.AddSolution(feet!.Value, new Solution([new ReagentQuantity(reagent, FixedPoint2.New(amount), data)]));
    }

    private void StepTo(float x)
    {
        Server.System<SharedTransformSystem>()
            .SetCoordinates(_emitter, TestMap!.GridCoords.Offset(new Vector2(x, 0.5f)));
    }

    private Entity<FootprintComponent>[] Footprints()
    {
        return SEntMan.AllEntities<FootprintComponent>().ToArray();
    }

    private Solution GetSolution(Entity<FootprintComponent> footprint)
    {
        Assert.That(Server.System<SharedSolutionContainerSystem>()
            .TryGetSolution(footprint.Owner, footprint.Comp.ContainerName, out _, out var solution), Is.True);
        return solution!;
    }

    [Test]
    public async Task StepsOnOneTileShareEntityAndKeepDna()
    {
        await Setup();
        EntityUid shared = default;

        await Server.WaitAssertion(() =>
        {
            Soak("DNA-A", 5);
            StepTo(0.3f);
            StepTo(0.55f);
            Soak("DNA-B", 5);
            StepTo(0.8f);

            var footprint = Footprints().Single();
            shared = footprint;
            var solution = GetSolution(footprint);
            var dna = solution.Contents
                .SelectMany(r => r.Reagent.EnsureReagentData().OfType<DnaData>())
                .Select(d => d.DNA);

            Assert.Multiple(() =>
            {
                Assert.That(footprint.Comp.Marks, Has.Count.EqualTo(3));
                Assert.That(solution.Volume, Is.EqualTo(FixedPoint2.New(7.5f)));
                Assert.That(dna, Is.EquivalentTo(new[] { "DNA-A", "DNA-B" }));
                Assert.That(SEntMan.GetComponent<ForensicsComponent>(footprint).DNAs, Is.SupersetOf(new[] { "DNA-A", "DNA-B" }));
                Assert.That(SEntMan.HasComponent<PhysicsComponent>(footprint), Is.False);
                Assert.That(SEntMan.HasComponent<FixturesComponent>(footprint), Is.False);
            });

            // На соседнем тайле появляется своя сущность.
            StepTo(1.3f);
            Assert.That(Footprints(), Has.Length.EqualTo(2));
            Assert.That(SEntMan.GetComponent<FootprintComponent>(shared).Marks, Has.Count.EqualTo(3));

            Server.PlayerMan.SetAttachedEntity(ServerSession!, _emitter);
        });

        await Pair.RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            var uid = Pair.ToClientUid(shared);
            var marks = CEntMan.GetComponent<FootprintComponent>(uid).Marks;
            var layers = CEntMan.GetComponent<SpriteComponent>(uid).AllLayers.Cast<SpriteComponent.Layer>().ToArray();

            Assert.That(marks, Has.Count.EqualTo(3));
            Assert.That(layers, Has.Length.EqualTo(3));
            for (var i = 0; i < marks.Count; i++)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(layers[i].Offset, Is.EqualTo(marks[i].Offset));
                    Assert.That(layers[i].State.Name, Is.EqualTo(marks[i].State));
                    Assert.That(layers[i].Color, Is.EqualTo(marks[i].Color));
                });
            }
        });
    }

    [Test]
    public async Task EnoughBloodTurnsIntoPuddleWithDna()
    {
        await Setup();

        await Server.WaitAssertion(() =>
        {
            Soak("DNA-A", 15);
            var x = 0.05f;
            for (var i = 0; i < 6; i++)
            {
                x = x > 0.5f ? 0.2f : 0.8f;
                StepTo(x);
            }

            Assert.That(Server.System<PuddleSystem>().TryGetPuddle(TestMap!.Tile, out var puddle), Is.True);
            var puddleComp = SEntMan.GetComponent<PuddleComponent>(puddle);
            Assert.That(Server.System<SharedSolutionContainerSystem>()
                .TryGetSolution(puddle, puddleComp.SolutionName, out _, out var solution), Is.True);
            Assert.That(solution!.Volume, Is.EqualTo(FixedPoint2.New(15)));
            Assert.That(solution.Contents.Single().Reagent.EnsureReagentData().OfType<DnaData>().Single().DNA, Is.EqualTo("DNA-A"));
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(Footprints(), Is.Empty));
    }

    [Test]
    public async Task MoppedFootprintsDryAndDisappear()
    {
        await Setup();

        await Server.WaitAssertion(() =>
        {
            Soak("DNA-A", 10);
            StepTo(0.3f);
            StepTo(0.55f);
            StepTo(0.8f);

            var mop = SEntMan.SpawnEntity(Mop, TestMap!.GridCoords);
            var absorbent = SEntMan.GetComponent<AbsorbentComponent>(mop);
            Assert.That(Server.System<SharedSolutionContainerSystem>()
                .TryGetSolution(mop, absorbent.SolutionName, out var absorbed), Is.True);

            // Один проход собирает все следы тайла, хотя их объём больше лимита сбора для одного следа.
            var footprint = Footprints().Single();
            Server.System<SharedAbsorbentSystem>()
                .CleanFootprints(_emitter, mop, absorbent, absorbed!.Value, [footprint], TestMap.GridCoords);

            Assert.That(GetSolution(footprint).GetTotalPrototypeQuantity("Blood"), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(absorbed.Value.Comp.Solution.GetTotalPrototypeQuantity("Blood"), Is.EqualTo(FixedPoint2.New(7.5f)));
        });

        // 2.5 единицы воды на след при скорости 0.3 в секунду сохнут 9 секунд.
        await Pair.RunSeconds(11);
        await Server.WaitAssertion(() => Assert.That(Footprints(), Is.Empty));
    }

    [Test]
    public async Task CleanerReactionRemovesTileFootprints()
    {
        await Setup();

        await Server.WaitPost(() =>
        {
            Soak("DNA-A", 5);
            StepTo(0.55f);
            StepTo(1.55f);
            Assert.That(Footprints(), Has.Length.EqualTo(2));

            Server.System<PuddleSystem>()
                .DoTileReactions(TestMap!.Tile, new Solution("SpaceCleaner", FixedPoint2.New(5)));
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var left = Footprints().Single();
            Assert.That(SEntMan.GetComponent<TransformComponent>(left).LocalPosition.X, Is.EqualTo(1.5f));
        });
    }
}
