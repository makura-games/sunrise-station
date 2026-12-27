#nullable enable

using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Pinpointer;
using Content.Server.Verbs;
using Content.Shared.Pinpointer;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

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
            var point = new EntityCoordinates(map.GridCoords.EntityId, map.GridCoords.Position + new System.Numerics.Vector2(32, 0));

            pointers.PointAt(pointer, null, point, "A");
            Assert.That(pointer.Comp.IsActive, Is.True);
            Assert.That(pointer.Comp.DistanceToTarget, Is.EqualTo(Distance.Far));
            Assert.That(pointer.Comp.TargetName, Is.EqualTo("A"));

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
}
