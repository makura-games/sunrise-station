#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.StasisPods;
using Content.Server.Body.Components;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.Storage.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Sunrise.Missions;

/// <summary>
/// Капсула с пострадавшим: внутри он дотянет до прихода спасателей, снаружи без врача - нет.
/// </summary>
[TestOf(typeof(StasisPodSystem))]
public sealed class StasisPodTest : MissionFixture
{
    private const string Pod = "SunriseMissionStasisPod";
    private const string Survivor = "SunriseMissionSurvivor";
    private const string Human = "MobHuman";

    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly EntityStorageSystem _storage = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private readonly WeldableSystem _weldable = default!;

    [Test]
    public async Task PodBuysTimeUntilItIsOpened()
    {
        EntityUid pod = default;
        EntityUid saved = default;
        EntityUid abandoned = default;
        EntityUid rescuer = default;
        var wounds = FixedPoint2.Zero;

        await Server.WaitAssertion(() =>
        {
            CreateStation(PlainStation, out var planet);
            pod = SSpawnAtPosition(Pod, new EntityCoordinates(planet, 5.5f, 12.5f));
            rescuer = SSpawnAtPosition(Human, new EntityCoordinates(planet, 6.5f, 12.5f));
            abandoned = SSpawnAtPosition(Survivor, new EntityCoordinates(planet, 5.5f, 16.5f));
            saved = SComp<EntityStorageComponent>(pod).Contents.ContainedEntities.Single();

            wounds = _damageable.GetTotalDamage(saved);
            Assert.That(_mobState.IsCritical(saved), Is.True, "The survivor can walk home without a medic");
            Assert.That(_damageable.GetTotalDamage(abandoned), Is.EqualTo(wounds));
        });
        await RunSeconds(20);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_damageable.GetTotalDamage(abandoned), Is.GreaterThan(wounds), "There is no hurry");
                Assert.That(_damageable.GetTotalDamage(saved), Is.EqualTo(wounds), "The pod does not buy any time");
            }

            Assert.That(_storage.TryOpenStorage(rescuer, pod), Is.False, "A jammed pod was opened by hand");
            _weldable.SetWeldedState(pod, false);
            Assert.That(_storage.TryOpenStorage(rescuer, pod), Is.True);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(SComp<EntityStorageComponent>(pod).Contents.ContainedEntities, Is.Empty);
                Assert.That(SEntMan.HasComponent<InStasisPodComponent>(saved), Is.False);
                Assert.That(SComp<RespiratorComponent>(saved).UpdateIntervalMultiplier,
                    Is.EqualTo(1f),
                    "The body is still slowed down outside the pod");
            }
        });
    }
}
