using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Atmos;
using Content.Server._Sunrise.PrometheusMetrics;
using Content.Shared.Atmos;
using Content.Shared.Tests;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Sunrise.PrometheusMetrics;

[TestOf(typeof(ServerLoadMetricsSystem))]
public sealed class ServerLoadMetricsTest : AtmosTest
{
    [SidedDependency(Side.Server)] private readonly ServerLoadMetricsSystem _metrics = default!;
    [SidedDependency(Side.Server)] private readonly SharedPhysicsSystem _physics = default!;
    [SidedDependency(Side.Server)] private readonly FixtureSystem _fixtures = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _maps = default!;

    protected override ResPath? TestMapPath => new("Maps/Test/Atmospherics/tile_atmosphere_test_room.yml");

    [Test]
    public async Task BurningTileIsCounted()
    {
        ServerLoad before = default;
        ServerLoad after = default;

        await Server.WaitPost(() =>
        {
            Assert.That(GetMarker(SEntMan.AllEntities<TestMarkerComponent>(), "source", out var source));
            before = _metrics.GetLoad();

            var mix = SAtmos.GetTileMixture(source, true)!;
            mix.AdjustMoles(Gas.Plasma, Moles);
            mix.AdjustMoles(Gas.Oxygen, Moles);
            var tile = _maps.LocalToTile(MapData.Grid, MapData.Grid, SComp<TransformComponent>(source).Coordinates);
            SAtmos.HotspotExpose((MapData.Grid.Owner, null), tile, 1000f, Atmospherics.CellVolume);

            after = _metrics.GetLoad();
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(after.HotspotTiles, Is.EqualTo(before.HotspotTiles + 1));
            Assert.That(after.ActiveTiles, Is.GreaterThan(0));
        });
    }

    [Test]
    public async Task AwakeBodiesAndContactsAreCounted()
    {
        EntityUid map = default;
        EntityUid first = default;
        EntityUid second = default;
        ServerLoad before = default;
        ServerLoad awake = default;
        ServerLoad paused = default;
        ServerLoad unpaused = default;
        ServerLoad asleep = default;

        await Server.WaitPost(() =>
        {
            before = _metrics.GetLoad();
            map = _maps.CreateMap(out var mapId);
            first = SpawnBody(new MapCoordinates(Vector2.Zero, mapId));
            second = SpawnBody(new MapCoordinates(new Vector2(0.5f, 0f), mapId));
        });

        await Server.WaitRunTicks(1);

        await Server.WaitPost(() =>
        {
            awake = _metrics.GetLoad();
            _maps.SetPaused(map, true);
            paused = _metrics.GetLoad();
            _maps.SetPaused(map, false);
            unpaused = _metrics.GetLoad();
            _physics.SetAwake((first, SComp<PhysicsComponent>(first)), false);
            _physics.SetAwake((second, SComp<PhysicsComponent>(second)), false);
            asleep = _metrics.GetLoad();

            // Карта создана в обход TestMap, поэтому сама она не удалится.
            SEntMan.DeleteEntity(map);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(awake.AwakeBodies, Is.GreaterThanOrEqualTo(before.AwakeBodies + 2));
            Assert.That(awake.AwakeBodyContacts, Is.GreaterThanOrEqualTo(before.AwakeBodyContacts + 2));
            Assert.That(paused.AwakeBodies, Is.EqualTo(awake.AwakeBodies - 2));
            Assert.That(paused.AwakeBodyContacts, Is.EqualTo(awake.AwakeBodyContacts - 2));
            Assert.That(unpaused, Is.EqualTo(awake));
            Assert.That(asleep.AwakeBodies, Is.EqualTo(awake.AwakeBodies - 2));
        });
    }

    private EntityUid SpawnBody(MapCoordinates coordinates)
    {
        var uid = SEntMan.SpawnEntity(null, coordinates);
        var body = SEntMan.AddComponent<PhysicsComponent>(uid);
        _physics.SetBodyType(uid, BodyType.Dynamic, body: body);
        _fixtures.TryCreateFixture(uid, new PhysShapeCircle(0.5f), "test", collisionLayer: 1, collisionMask: 1, body: body);
        _physics.SetCanCollide(uid, true, body: body);
        _physics.WakeBody(uid, body: body);
        return uid;
    }
}
