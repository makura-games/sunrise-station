#nullable enable
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.Movement.Carrying;
using Content.Server.Salvage;
using Content.Shared._Sunrise.Salvage.Fulton;
using Content.Shared.Foldable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Salvage.Fulton;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Salvage;

/// <summary>
/// Медицинский фултон: кого он поднимает, куда доставляет и кто остаётся на месте.
/// </summary>
[TestOf(typeof(MedevacFultonSystem))]
public sealed class MedevacFultonTest : SurfaceFixture
{
    private const string Fulton = "SunriseMedevacFultonTestFulton";
    private const string Beacon = "FultonBeacon";
    private const string Human = "MobHuman";

    // Настоящий фултон крепят три секунды, и ещё двадцать он ждёт взлёта.
    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: SunriseFultonMedevac
  id: {Fulton}
  components:
  - type: Fulton
    applyDuration: 1
    duration: 1
";

    [SidedDependency(Side.Server)] private readonly CarryingSystem _carrying = default!;
    [SidedDependency(Side.Server)] private readonly FoldableSystem _foldable = default!;
    [SidedDependency(Side.Server)] private readonly PullingSystem _pulling = default!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interaction = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;

    [Test]
    public async Task NobodyConsciousIsLifted()
    {
        var (medic, patient, fulton, _) = await SpawnCrew();

        await Use(medic, fulton, patient);
        await Use(medic, fulton, medic);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.HasComponent<FultonedComponent>(patient), Is.False, "It would be a kidnapping");
                Assert.That(SEntMan.HasComponent<FultonedComponent>(medic), Is.False, "It would be a free way home");
                Assert.That(SComp<StackComponent>(fulton).Count, Is.EqualTo(3));
            }
        });
    }

    [TestCase(false, Description = "Медик тащит раненого")]
    [TestCase(true, Description = "Медик несёт раненого на руках")]
    [TestOf(typeof(FultonSystem))]
    public async Task PatientLeavesWithoutTheMedic(bool carried)
    {
        var (medic, patient, fulton, beacon) = await SpawnCrew();
        await Server.WaitAssertion(() => WoundTo(patient, MobState.Critical));
        await Use(medic, fulton, patient);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<FultonedComponent>(patient), Is.True, "The fulton is not attached");
            Assert.That(SComp<StackComponent>(fulton).Count, Is.EqualTo(2));

            Assert.That(_hands.TryDrop(medic, fulton), Is.True);
            MoveTo(patient, 0, 0);
            Assert.That(
                carried ? _carrying.TryStartCarry(medic, patient) : _pulling.TryStartPull(medic, patient),
                Is.True);
        });

        // За это время фултон взлетит, и уцелевшая сцепка показала бы себя на первом же шаге медика
        await RunServer(1.2f);
        await Server.WaitPost(() => MoveTo(medic, -3, 0));
        await RunServer(0.2f);

        await Server.WaitAssertion(() =>
        {
            var distance = _transform.GetWorldPosition(patient) - _transform.GetWorldPosition(beacon);
            Assert.That(distance.Length(), Is.LessThan(2f), "The patient is not at the beacon");
            Assert.That(GetTile(medic), Is.EqualTo(new Vector2i(-3, 0)), "The medic must stay");
        });
    }

    /// <summary>
    /// Медик с фултоном, который привязан к разложенному маяку вдали от него, и здоровый человек рядом.
    /// </summary>
    private async Task<(EntityUid Medic, EntityUid Patient, EntityUid Fulton, EntityUid Beacon)> SpawnCrew()
    {
        var medic = await SpawnAtPosition(Human, At(0, 0));
        var patient = await SpawnAtPosition(Human, At(1, 0));
        var fulton = await SpawnAtPosition(Fulton, At(0, 0));
        var beacon = await SpawnAtPosition(Beacon, At(8, 0));

        await Server.WaitAssertion(() =>
        {
            Assert.That(_hands.TryPickupAnyHand(medic, fulton), Is.True);
            Assert.That(_foldable.TrySetFolded(beacon, SComp<FoldableComponent>(beacon), false), Is.True);
            _interaction.InteractUsing(medic, fulton, beacon, At(8, 0));
        });

        return (medic, patient, fulton, beacon);
    }

    /// <summary>
    /// Пробует прицепить фултон и ждёт, сколько заняла бы работа.
    /// </summary>
    private async Task Use(EntityUid medic, EntityUid fulton, EntityUid target)
    {
        await Server.WaitPost(() =>
            _interaction.InteractUsing(medic, fulton, target, SComp<TransformComponent>(target).Coordinates));
        await RunServer(1.2f);
    }
}
