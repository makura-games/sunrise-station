#nullable enable

using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Pinpointer;
using Content.Server.Shuttles.Events;
using Content.Server.Verbs;
using Content.Shared.Pinpointer;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Pinpointer;

public sealed class PinpointerSwitchTargetTest : GameTest
{
    [Test]
    public async Task SwitchTargetRequiresActiveComponentSearch()
    {
        await Server.WaitAssertion(() =>
        {
            var verbs = SEntMan.System<VerbSystem>();
            var pointers = SEntMan.System<PinpointerSystem>();
            var user = SSpawn("MobHuman");
            var universal = SSpawn("PinpointerUniversal");
            var nuclear = SSpawn("PinpointerNuclear");
            var text = Loc.GetString("pinpointer-switch-target");

            Verb? SwitchVerb(EntityUid uid) => verbs.GetLocalVerbs(uid, user, typeof(AlternativeVerb), force: true)
                .SingleOrDefault(verb => verb.Text == text);

            pointers.SetActive(universal, true);
            Assert.That(SwitchVerb(universal), Is.Null);
            Assert.That(SwitchVerb(nuclear), Is.Null);

            var first = SSpawn("NukeDisk");
            var second = SSpawn("NukeDisk");
            pointers.SetActive(nuclear, true);
            pointers.SetTarget(nuclear, first);
            var verb = SwitchVerb(nuclear);
            Assert.That(verb, Is.Not.Null);
            verb!.Act!();
            Assert.That(SComp<PinpointerComponent>(nuclear).Target, Is.EqualTo(second));

            pointers.SetActive(nuclear, false);
            verb.Act!();
            Assert.That(SComp<PinpointerComponent>(nuclear).Target, Is.EqualTo(second));
        });
    }

    [Test]
    public async Task CoordinateTargetCanBeReplacedAndCleared()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var pointers = SEntMan.System<PinpointerSystem>();
            var pointer = SEntity<PinpointerComponent>(SSpawnAtPosition("PinpointerNuclear", map.GridCoords));
            var originalName = pointer.Comp.TargetName;
            var disk = SSpawnAtPosition("NukeDisk", map.GridCoords);
            var point = new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + new Vector2(32, 0));

            pointers.PointAt(pointer, null, point, "A");
            Assert.That(pointer.Comp.IsActive, Is.True);
            Assert.That(pointer.Comp.DistanceToTarget, Is.EqualTo(Distance.Far));
            Assert.That(pointer.Comp.TargetName, Is.EqualTo("A"));

            var ftl = new FTLCompletedEvent(map.GridCoords.EntityId, map.MapUid);
            SEntMan.EventBus.RaiseLocalEvent(map.GridCoords.EntityId, ref ftl, true);
            Assert.That(pointer.Comp.CoordinateTarget, Is.EqualTo(point));
            Assert.That(pointer.Comp.Target, Is.Null);

            pointers.SetTarget(pointer.Owner, null);
            Assert.That(pointer.Comp.IsActive, Is.True);
            Assert.That(pointer.Comp.CoordinateTarget, Is.Null);
            Assert.That(pointer.Comp.DistanceToTarget, Is.EqualTo(Distance.Unknown));
            AssertScreen(pointer.Owner, Distance.Unknown);

            pointers.PointAt(pointer, null, EntityCoordinates.Invalid, "B");
            Assert.That(pointer.Comp.DistanceToTarget, Is.EqualTo(Distance.Unknown));
            pointers.PointAt(pointer, disk);
            Assert.That(pointer.Comp.CoordinateTarget, Is.Null);
            Assert.That(pointer.Comp.TargetName, Is.EqualTo(originalName));
            Assert.That(pointer.Comp.DistanceToTarget, Is.EqualTo(Distance.Reached));

            pointers.PointAt(pointer, null, point, "A");
            Assert.That(pointer.Comp.Target, Is.Null);
            pointers.SetTarget(pointer.Owner, disk);
            Assert.That(pointer.Comp.CoordinateTarget, Is.Null);
            Assert.That(pointer.Comp.DistanceToTarget, Is.EqualTo(Distance.Reached));

            pointers.PointAt(pointer, null, point, "A");
            pointers.PointAt(pointer, null);
            Assert.That(pointer.Comp.IsActive, Is.False);
            Assert.That(pointer.Comp.CoordinateTarget, Is.Null);
            Assert.That(pointer.Comp.TargetName, Is.EqualTo(originalName));
            Assert.That(pointer.Comp.DistanceToTarget, Is.EqualTo(Distance.Unknown));
        });
    }

    [Test]
    public async Task CoordinateTargetFollowsGrid()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var pointers = SEntMan.System<PinpointerSystem>();
            var transform = SEntMan.System<SharedTransformSystem>();
            var pointer = SEntity<PinpointerComponent>(SSpawnAtPosition("PinpointerNuclear", map.GridCoords));
            var origin = transform.GetMapCoordinates(pointer.Owner).Position;
            var grid = SEntMan.System<SharedMapSystem>().CreateGridEntity(map.MapId);
            transform.SetWorldPosition(grid.Owner, origin + new Vector2(32, 0));
            pointers.PointAt(pointer, null, new EntityCoordinates(grid.Owner, new Vector2(4, 0)));
            AssertScreen(pointer.Owner, Distance.Far);
            var angle = pointer.Comp.ArrowAngle;

            transform.SetWorldPosition(grid.Owner, origin);
            pointers.Update(0f);
            AssertScreen(pointer.Owner, Distance.Close);
            transform.SetWorldRotation(grid.Owner, Angle.FromDegrees(90));
            pointers.Update(0f);
            var rotated = pointer.Comp.ArrowAngle;
            Assert.That(rotated.EqualsApprox(angle + Angle.FromDegrees(90), 0.01), Is.True);

            SEntMan.DeleteEntity(grid.Owner);
            pointers.Update(0f);
            Assert.That(pointer.Comp.HasTarget, Is.False);
            AssertScreen(pointer.Owner, Distance.Unknown);
        });
    }

    private void AssertScreen(EntityUid pointer, Distance expected)
    {
        var appearance = SEntMan.System<SharedAppearanceSystem>();
        Assert.That(appearance.TryGetData<Distance>(pointer, PinpointerVisuals.TargetDistance, out var distance), Is.True);
        Assert.That(distance, Is.EqualTo(expected));
    }
}
