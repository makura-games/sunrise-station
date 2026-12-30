using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.Explosion.Components;
using Content.Server._Sunrise.Explosion.EntitySystems;
using Content.Shared.Sticky.Components;
using Content.Shared.Sticky.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Explosion;

/// <summary>
/// Проверяет направление Х-4 на повёрнутых гридах и обычный взрыв при креплении к мобу.
/// </summary>
[TestOf(typeof(ShapedExplosiveSystem))]
public sealed class ShapedExplosiveTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestCase(0, 0)]
    [TestCase(30, 30)]
    [TestCase(45, 45)]
    [TestCase(0, 180)]
    [TestCase(30, 210)]
    [TestCase(45, 225)]
    public async Task ExplosionFollowsGridCardinalDirection(double placementDegrees, double explosionDegrees)
    {
        var transform = SEntMan.System<SharedTransformSystem>();
        var shaped = SEntMan.System<ShapedExplosiveSystem>();
        EntityUid map = default;
        EntityUid charge = default;
        EntityUid grid = default;
        MapCoordinates epicenter = default;
        bool prepared = false;

        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            map = maps.CreateMap(out var mapId);
            var gridEntity = maps.CreateGridEntity(mapId);
            grid = gridEntity.Owner;
            maps.SetTile(gridEntity, Vector2i.Zero, new Tile(1));
            transform.SetWorldPosition(grid, new Vector2(12, -7));
            transform.SetWorldRotation(grid, Angle.FromDegrees(placementDegrees));

            // Небольшое смещение установщика проверяет округление именно относительно тайлов грида.
            var user = SEntMan.SpawnEntity(null, new EntityCoordinates(grid, -0.5f, 0.8f));
            var target = SEntMan.SpawnEntity(null, new EntityCoordinates(grid, 0.5f, 0.5f));
            charge = SEntMan.SpawnEntity("X4", new EntityCoordinates(grid, -0.5f, 0.8f));
            SEntMan.System<StickySystem>().StickToEntity(
                (charge, SEntMan.GetComponent<StickyComponent>(charge)), target, user);

            // Шаттл поворачивается после приклеивания и запуска таймера.
            transform.SetWorldRotation(grid, Angle.FromDegrees(explosionDegrees));
            epicenter = transform.GetMapCoordinates(charge);
            prepared = shaped.TryPrepareExplosion(charge, ref epicenter, user);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(prepared, Is.True);
            Assert.That(SEntMan.GetComponent<ShapedExplosiveComponent>(charge).DirectionGrid, Is.EqualTo(grid));
            var localEpicenter = transform.ToCoordinates(grid, epicenter).Position;
            Assert.That(localEpicenter.X, Is.EqualTo(2.5f).Within(0.0001f));
            Assert.That(localEpicenter.Y, Is.EqualTo(0.5f).Within(0.0001f));
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(map));
    }

    [Test]
    public async Task ChargeStuckToMobKeepsOriginalEpicenter()
    {
        EntityUid map = default;
        EntityUid charge = default;
        EntityUid target = default;
        MapCoordinates original = default;
        MapCoordinates epicenter = default;
        bool prepared = true;

        await Server.WaitPost(() =>
        {
            map = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            var user = SEntMan.SpawnEntity(null, new EntityCoordinates(map, -1, 0));
            target = SEntMan.SpawnEntity("MobHuman", new EntityCoordinates(map, 0, 0));
            charge = SEntMan.SpawnEntity("X4", new EntityCoordinates(map, -1, 0));
            SEntMan.System<StickySystem>().StickToEntity(
                (charge, SEntMan.GetComponent<StickyComponent>(charge)), target, user);

            original = SEntMan.System<SharedTransformSystem>().GetMapCoordinates(charge);
            epicenter = original;
            prepared = SEntMan.System<ShapedExplosiveSystem>().TryPrepareExplosion(charge, ref epicenter, user);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<StickyComponent>(charge).StuckTo, Is.EqualTo(target));
            Assert.That(SEntMan.GetComponent<ShapedExplosiveComponent>(charge).Direction, Is.Null);
            Assert.That(prepared, Is.False);
            Assert.That(epicenter, Is.EqualTo(original));
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(map));
    }
}
