using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Sunrise.Xenobiology;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Xenobiology;

public sealed class SlimeFloorTest : GameTest
{
    [SidedDependency(Side.Server)] private readonly ITileDefinitionManager _tiles = default!;

    [Test]
    public async Task SpeedTracksFloorAndWornGel()
    {
        await Server.WaitAssertion(() =>
        {
            var em = Server.EntMan;
            var map = Server.System<SharedMapSystem>();
            var transform = Server.System<SharedTransformSystem>();
            var inventory = Server.System<InventorySystem>();
            var mapUid = map.CreateMap(out var mapId);
            var grid = map.CreateGridEntity(mapId);
            var plating = new Tile(_tiles["Plating"].TileId);
            var blue = new Tile(_tiles["SunriseFloorBluespace"].TileId);
            var sepia = new Tile(_tiles["FloorSepia"].TileId);
            map.SetTile(grid, Vector2i.Zero, plating);
            map.SetTile(grid, new Vector2i(1, 0), blue);
            map.SetTile(grid, new Vector2i(2, 0), blue);
            map.SetTile(grid, new Vector2i(3, 0), sepia);
            var position = new EntityCoordinates(grid.Owner, 0.5f, 0.5f);
            var human = em.SpawnEntity("MobHuman", position);
            var speed = em.GetComponent<MovementSpeedModifierComponent>(human);
            var walk = speed.CurrentWalkSpeed;
            var sprint = speed.CurrentSprintSpeed;

            void CheckSpeed(float multiplier)
            {
                Assert.That(speed.CurrentWalkSpeed, Is.EqualTo(walk * multiplier).Within(0.001f));
                Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(sprint * multiplier).Within(0.001f));
            }

            transform.SetLocalPosition(human, new Vector2(1.5f, 0.5f));
            CheckSpeed(1.25f);
            transform.SetLocalPosition(human, new Vector2(2.5f, 0.5f));
            CheckSpeed(1.25f);
            transform.SetLocalPosition(human, new Vector2(3.5f, 0.5f));
            CheckSpeed(0.45f);
            var uniform = em.SpawnEntity("ClothingUniformJumpsuitColorGrey", em.GetComponent<TransformComponent>(human).Coordinates);
            Assert.That(inventory.TryEquip(human, uniform, "jumpsuit"));
            CheckSpeed(0.45f);
            em.EnsureComponent<SlimeRedGelCoatedComponent>(uniform);
            CheckSpeed(1f);
            Assert.That(inventory.TryUnequip(human, "jumpsuit"));
            CheckSpeed(0.45f);
            map.SetTile(grid, new Vector2i(3, 0), blue);
            CheckSpeed(1.25f);
            transform.SetLocalPosition(human, position.Position);
            CheckSpeed(1f);
            em.DeleteEntity(mapUid);
        });
    }
}
