#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.TileLayouts;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Encounters;

/// <summary>
/// Арена Иерофанта не запирает ни игроков, ни босса, а её укрытия нельзя сломать.
/// </summary>
public sealed class HierophantArenaTest : SurfaceFixture
{
    private const string Hierophant = "SunriseMobHierophant";
    private const string Wall = "SunriseHierophantWall";
    private const string Pillar = "SunriseHierophantPillar";
    private const string Arena = "SunriseHierophantArena";

    // На сколько тайлов арена простирается от босса в каждую сторону
    private const int ArenaRadius = 11;

    private static readonly Vector2i[] Directions = [Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right];

    [SidedDependency(Side.Server)] private readonly TileLayoutSystem _layout = default!;
    [SidedDependency(Side.Server)] private readonly TurfSystem _turf = default!;

    [SetUp]
    public async Task PlaceArena()
    {
        await Server.WaitPost(() => _layout.Place(Ground, Vector2i.Zero, SProtoMan.Index<TileLayoutPrototype>(Arena)));
        await Server.WaitRunTicks(1);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void EveryTileIsWithinReachAndEverySideHasAnExit()
    {
        Assert.That(Find(Hierophant).Select(GetTile), Is.EqualTo(new[] { Vector2i.Zero }));

        var free = GetFreeTiles();
        var reached = new HashSet<Vector2i> { Vector2i.Zero };
        var queue = new Queue<Vector2i>(reached);
        while (queue.TryDequeue(out var tile))
        {
            foreach (var direction in Directions)
            {
                var next = tile + direction;
                if (free.Contains(next) && reached.Add(next))
                    queue.Enqueue(next);
            }
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reached, Has.Count.EqualTo(free.Count), "There are closed pockets");
            Assert.That(reached.Min(tile => tile.X), Is.EqualTo(-ArenaRadius), "West exit");
            Assert.That(reached.Max(tile => tile.X), Is.EqualTo(ArenaRadius), "East exit");
            Assert.That(reached.Min(tile => tile.Y), Is.EqualTo(-ArenaRadius), "South exit");
            Assert.That(reached.Max(tile => tile.Y), Is.EqualTo(ArenaRadius), "North exit");
        }
    }

    [Test]
    public async Task CoverStopsBulletsAndCannotBeBroken()
    {
        var cover = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            cover.AddRange(Find(Wall));
            cover.AddRange(Find(Pillar));

            foreach (var uid in cover)
            {
                Damage(uid, LethalDamage);
            }
        });

        await Server.WaitRunTicks(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(cover, Is.Not.Empty);
            Assert.That(cover.Where(uid => SEntMan.Deleted(uid)), Is.Empty);

            var open = cover
                .Select(GetTile)
                .Where(tile => !_turf.IsTileBlocked(Ground, tile, CollisionGroup.BulletImpassable, Ground.Comp));
            Assert.That(open, Is.Empty);
        });
    }

    private HashSet<Vector2i> GetFreeTiles()
    {
        var free = new HashSet<Vector2i>();
        for (var x = -ArenaRadius; x <= ArenaRadius; x++)
        {
            for (var y = -ArenaRadius; y <= ArenaRadius; y++)
            {
                if (!_turf.IsTileBlocked(Ground, new Vector2i(x, y), CollisionGroup.MobMask, Ground.Comp))
                    free.Add(new Vector2i(x, y));
            }
        }

        return free;
    }
}
