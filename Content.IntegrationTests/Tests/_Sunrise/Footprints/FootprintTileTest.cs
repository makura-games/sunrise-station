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
using Content.Shared.Interaction;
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
    private const string Cleaner = "SunriseFootprintTestCleaner";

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

- type: entity
  id: {Cleaner}
  parent: {Mop}
  components:
  - type: Sprite
  - type: Physics
    bodyType: KinematicController
  - type: MovementIgnoreGravity
  - type: FootprintAreaCleaner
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

        await Server.WaitPost(() =>
        {
            Soak("DNA-A", 1);
            StepTo(0.3f);
            StepTo(0.55f);
            Soak("DNA-B", 4);
            StepTo(0.8f);
        });

        await Server.WaitAssertion(() =>
        {
            var footprint = Footprints().Single();
            shared = footprint;
            var solution = GetSolution(footprint);
            var dna = solution.Contents
                .SelectMany(r => r.Reagent.EnsureReagentData().OfType<DnaData>())
                .Select(d => d.DNA);

            Assert.Multiple(() =>
            {
                Assert.That(footprint.Comp.Marks, Has.Count.EqualTo(3));
                Assert.That(solution.Volume, Is.EqualTo(FixedPoint2.New(1.5f)));
                Assert.That(dna, Is.EquivalentTo(new[] { "DNA-A", "DNA-B" }));
                Assert.That(SEntMan.GetComponent<ForensicsComponent>(footprint).DNAs, Is.SupersetOf(new[] { "DNA-A", "DNA-B" }));
                Assert.That(SEntMan.HasComponent<PhysicsComponent>(footprint), Is.False);
                Assert.That(SEntMan.HasComponent<FixturesComponent>(footprint), Is.False);
            });
        });

        await Server.WaitPost(() =>
        {
            // На соседнем тайле появляется своя сущность.
            StepTo(1.3f);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, _emitter);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(Footprints(), Has.Length.EqualTo(2));
            Assert.That(SEntMan.GetComponent<FootprintComponent>(shared).Marks, Has.Count.EqualTo(3));
        });

        // Даём клиенту время получить сущность следа и применить состояние её слоёв.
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
    public async Task FullTileKeepsBloodOnFeet()
    {
        await Setup();

        await Server.WaitAssertion(() =>
        {
            var solutions = Server.System<SharedSolutionContainerSystem>();
            var emitter = SEntMan.GetComponent<FootprintEmitterComponent>(_emitter);
            var x = 0.05f;

            void Walk(int steps)
            {
                for (var i = 0; i < steps; i++)
                {
                    x = x > 0.5f ? 0.2f : 0.8f;
                    StepTo(x);
                }
            }

            // 20 единиц тайла набираются за 40 шагов, запаса на ногах хватает на 10.
            for (var i = 0; i < 4; i++)
            {
                Soak("DNA-A", 5);
                Walk(10);
            }

            Soak("DNA-B", 5);
            Walk(10);

            Assert.That(solutions.TryGetSolution(_emitter, emitter.FootsSolutionName, out _, out var feet), Is.True);
            var footprint = Footprints().Single();
            var solution = GetSolution(footprint);

            Assert.Multiple(() =>
            {
                Assert.That(Server.System<PuddleSystem>().TryGetPuddle(TestMap!.Tile, out _), Is.False);
                Assert.That(footprint.Comp.Marks, Has.Count.EqualTo(FootprintComponent.MaxMarks));
                Assert.That(solution.Volume, Is.EqualTo(FixedPoint2.New(20)));
                Assert.That(solution.Contents.Single().Reagent.EnsureReagentData().OfType<DnaData>().Single().DNA, Is.EqualTo("DNA-A"));
                Assert.That(feet!.Volume, Is.EqualTo(FixedPoint2.New(5)));
            });
        });
    }

    [Test]
    public async Task MoppedFootprintsDryAndDisappear()
    {
        await Setup();
        EntityUid mop = default;
        Entity<FootprintComponent> footprint = default;
        FootprintMark[] original = [];

        await Server.WaitPost(() =>
        {
            Soak("DNA-A", 5);
            StepTo(0.3f);
            StepTo(0.55f);
            StepTo(0.8f);

            mop = SEntMan.SpawnEntity(Mop, TestMap!.GridCoords);
            footprint = Footprints().Single();
            original = footprint.Comp.Marks.ToArray();

            // Один клик шваброй по следу собирает все следы тайла.
            Server.System<SharedInteractionSystem>()
                .InteractDoAfter(_emitter, mop, footprint, TestMap.GridCoords.Offset(new Vector2(0.3f, 0.5f)), true, needHand: false);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetSolution(footprint).GetTotalPrototypeQuantity("Blood"), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(GetAbsorbed(mop, "Blood"), Is.EqualTo(FixedPoint2.New(1.5f)));
            Assert.That(SEntMan.GetComponent<ForensicsComponent>(footprint).DNAs, Is.Empty);
            var waterColor = GetSolution(footprint).GetColor(SProtoMan);
            Assert.That(footprint.Comp.Marks, Is.EqualTo(original.Select(mark =>
                mark with { Color = waterColor.WithAlpha(mark.Color.A) })));
        });

        // 1.5 единицы воды при скорости 0.3 в секунду сохнут 5 секунд.
        await Pair.RunSeconds(7);
        await Server.WaitAssertion(() => Assert.That(Footprints(), Is.Empty));
    }

    /// <summary>
    /// Новая грязь не закрепляет вымытые отпечатки, а следы самой воды рядом с ней остаются.
    /// </summary>
    [TestCase("Blood", 1)]
    [TestCase("Water", 4)]
    public async Task NewStepReplacesWashedMarks(string oldReagent, int expectedMarks)
    {
        await Setup();
        Entity<FootprintComponent> footprint = default;

        await Server.WaitPost(() =>
        {
            Soak("DNA-A", 1.5f, oldReagent);
            StepTo(0.3f);
            StepTo(0.55f);
            StepTo(0.8f);

            footprint = Footprints().Single();
            if (oldReagent == "Blood")
            {
                var mop = SEntMan.SpawnEntity(Mop, TestMap!.GridCoords);
                Server.System<SharedInteractionSystem>()
                    .InteractDoAfter(_emitter, mop, footprint, TestMap.GridCoords.Offset(new Vector2(0.3f, 0.5f)), true, needHand: false);
            }
        });

        await Server.WaitAssertion(() => Assert.That(footprint.Comp.Marks, Has.Count.EqualTo(3)));

        await Server.WaitPost(() =>
        {
            Soak("DNA-B", 5);
            StepTo(0.55f);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(footprint.Comp.Marks, Has.Count.EqualTo(expectedMarks));
            Assert.That(footprint.Comp.Marks[^1].Evaporates, Is.False);
            if (oldReagent == "Blood")
                Assert.That(SEntMan.GetComponent<ForensicsComponent>(footprint).DNAs, Does.Not.Contain("DNA-A"));
        });
    }

    /// <summary>
    /// Высыхающая лужа или след не должны мешать убрать остальную грязь на тайле.
    /// </summary>
    [TestCase("Water", "Blood")]
    [TestCase("Blood", "Water")]
    [TestCase("Blood", "Blood")]
    [TestCase(null, "Blood")]
    public async Task AreaCleanerCleansTileInOnePass(string puddleReagent, string footprintReagent)
    {
        await Setup();
        EntityUid cleaner = default;

        await Server.WaitPost(() =>
        {
            Soak("DNA-A", 5, footprintReagent);
            StepTo(0.3f);
            StepTo(0.55f);
            StepTo(0.8f);

            if (puddleReagent != null)
            {
                Assert.That(Server.System<PuddleSystem>()
                    .TrySpillAt(TestMap!.Tile, new Solution(puddleReagent, FixedPoint2.New(4)), out _, sound: false), Is.True);
            }

            cleaner = SEntMan.SpawnEntity(Cleaner, TestMap!.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            Server.System<SharedTransformSystem>()
                .SetCoordinates(cleaner, TestMap.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
        });

        await Server.WaitAssertion(() =>
        {
            // В луже 4 единицы, в трёх следах вместе 1.5.
            var expected = (puddleReagent == "Blood" ? 4f : 0f) + (footprintReagent == "Blood" ? 1.5f : 0f);
            Assert.That(GetAbsorbed(cleaner, "Blood"), Is.EqualTo(FixedPoint2.New(expected)));
        });
    }

    private FixedPoint2 GetAbsorbed(EntityUid mop, string reagent)
    {
        var name = SEntMan.GetComponent<AbsorbentComponent>(mop).SolutionName;
        Assert.That(Server.System<SharedSolutionContainerSystem>().TryGetSolution(mop, name, out _, out var solution), Is.True);
        return solution!.GetTotalPrototypeQuantity(reagent);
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
