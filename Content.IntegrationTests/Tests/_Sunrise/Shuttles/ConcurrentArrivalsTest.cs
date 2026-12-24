#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Sunrise.Shuttles.Components;
using Content.Server.Shuttles;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Shuttles;

[TestFixture]
public sealed class ConcurrentArrivalsTest
{
    private const int LandingTickBudget = 600;
    private const int TicksPerPoll = 5;

    [Test]
    [Description("prevents a second arrivals shuttle from targeting a different dock when its landing area overlaps the first shuttle")]
    public async Task ReservedDockDoesNotAllowOverlappingArrivalArea()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var docking = server.System<DockingSystem>();
        var map = await pair.CreateTestMap();

        DockingConfig? firstConfig = null;
        DockingConfig? secondConfig = null;
        var hasFirstConfig = false;
        var hasSecondConfig = false;

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(map.Grid);

            var station = MakeStation(pair, map.MapId, 8, 2, 5);
            var first = MakeShuttle(pair, map.MapId, new Vector2(-100f, 0f));
            var second = MakeShuttle(pair, map.MapId, new Vector2(-200f, 0f));

            firstConfig = docking.GetDockingConfig(first, station);
            if (firstConfig == null)
                return;

            hasFirstConfig = true;
            Reserve(entMan, first, firstConfig);

            secondConfig = docking.GetDockingConfig(second, station);
            hasSecondConfig = secondConfig != null;
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(hasFirstConfig, Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(hasSecondConfig && SharesTargetDock(firstConfig!, secondConfig!), Is.False,
                    "the second shuttle reused a dock reserved by the first shuttle");
                Assert.That(hasSecondConfig && HasOverlappingArea(firstConfig!, secondConfig!), Is.False,
                    "the second shuttle was dispatched into an area reserved by the first shuttle");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    [Description("ftls two arrivals shuttles to non-overlapping docks in the same tick and keeps both passengers alive")]
    public async Task NonOverlappingArrivalsCanFtlConcurrently()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var docking = server.System<DockingSystem>();
        var shuttleSystem = server.System<ShuttleSystem>();
        var map = await pair.CreateTestMap();

        var first = EntityUid.Invalid;
        var second = EntityUid.Invalid;
        var firstDock = EntityUid.Invalid;
        var secondDock = EntityUid.Invalid;
        var firstPassenger = EntityUid.Invalid;
        var secondPassenger = EntityUid.Invalid;
        DockingConfig? firstConfig = null;
        DockingConfig? secondConfig = null;
        var hasFirstConfig = false;
        var hasSecondConfig = false;

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(map.Grid);

            var station = MakeStation(pair, map.MapId, 14, 2, 10);
            first = MakeShuttle(pair, map.MapId, new Vector2(-100f, 0f));
            second = MakeShuttle(pair, map.MapId, new Vector2(-200f, 0f));
            firstDock = GetShuttleDock(entMan, first);
            secondDock = GetShuttleDock(entMan, second);
            firstPassenger = entMan.SpawnEntity("MobHuman", new EntityCoordinates(first, 0.5f, 1.5f));
            secondPassenger = entMan.SpawnEntity("MobHuman", new EntityCoordinates(second, 0.5f, 1.5f));

            entMan.AddComponent<SunriseArrivalsShuttleComponent>(first);
            entMan.AddComponent<SunriseArrivalsShuttleComponent>(second);

            firstConfig = docking.GetDockingConfig(first, station);
            if (firstConfig == null)
                return;

            hasFirstConfig = true;
            Reserve(entMan, first, firstConfig);

            secondConfig = docking.GetDockingConfig(second, station);
            if (secondConfig == null)
                return;

            hasSecondConfig = true;
            Reserve(entMan, second, secondConfig);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(hasFirstConfig, Is.True);
            Assert.That(hasSecondConfig, Is.True);
            Assert.That(HasOverlappingArea(firstConfig!, secondConfig!), Is.False);
        });

        await server.WaitPost(() =>
        {
            shuttleSystem.FTLToCoordinates(first,
                entMan.GetComponent<ShuttleComponent>(first),
                firstConfig!.Coordinates,
                firstConfig.Angle,
                startupTime: 0f,
                hyperspaceTime: 0f);
            shuttleSystem.FTLToCoordinates(second,
                entMan.GetComponent<ShuttleComponent>(second),
                secondConfig!.Coordinates,
                secondConfig.Angle,
                startupTime: 0f,
                hyperspaceTime: 0f);
        });

        await WaitForLanding(pair, first, second);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(first), Is.False);
                Assert.That(entMan.Deleted(second), Is.False);
                Assert.That(entMan.Deleted(firstPassenger), Is.False);
                Assert.That(entMan.Deleted(secondPassenger), Is.False);
                Assert.That(entMan.GetComponent<DockingComponent>(firstDock).Docked, Is.True);
                Assert.That(entMan.GetComponent<DockingComponent>(secondDock).Docked, Is.True);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    [Description("allows four 4x7 arrivals shuttles to dock simultaneously on four flush docks spaced 7 tiles apart")]
    public async Task FlushAdjacentFourDocksAllowAllFourArrivalsConcurrently()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var docking = server.System<DockingSystem>();
        var shuttleSystem = server.System<ShuttleSystem>();
        var map = await pair.CreateTestMap();

        var shuttles = new EntityUid[4];
        var shuttleDocks = new EntityUid[4];
        var configs = new DockingConfig?[4];

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(map.Grid);

            var station = MakeFlushFourDockBay(pair, map.MapId);
            for (var i = 0; i < 4; i++)
            {
                var shuttle = MakeDepartShuttle(pair, map.MapId, new Vector2(-100f * (i + 1), 0f));
                shuttles[i] = shuttle;
                shuttleDocks[i] = GetShuttleDock(entMan, shuttle);
                entMan.AddComponent<SunriseArrivalsShuttleComponent>(shuttle);

                configs[i] = docking.GetDockingConfig(shuttle, station, "DockArrivals", ignored: false);
                if (configs[i] != null)
                    Reserve(entMan, shuttle, configs[i]!);
            }
        });

        await server.WaitAssertion(() =>
        {
            var prev = string.Join(", ", configs.Where(c => c != null).Select(c => $"{c!.Coordinates}:{c.Area}"));
            for (var i = 0; i < 4; i++)
            {
                Assert.That(configs[i], Is.Not.Null, $"shuttle {i} failed to find a docking config on flush 4-dock bay (found: {prev})");
            }
        });

        await server.WaitPost(() =>
        {
            for (var i = 0; i < 4; i++)
            {
                shuttleSystem.FTLToCoordinates(
                    shuttles[i],
                    entMan.GetComponent<ShuttleComponent>(shuttles[i]),
                    configs[i]!.Coordinates,
                    configs[i]!.Angle,
                    startupTime: 0f,
                    hyperspaceTime: 0f);
            }
        });

        await WaitForLanding(pair, shuttles);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                for (var i = 0; i < 4; i++)
                {
                    Assert.That(entMan.Deleted(shuttles[i]), Is.False, $"shuttle {i} was deleted");
                    Assert.That(entMan.GetComponent<DockingComponent>(shuttleDocks[i]).Docked, Is.True,
                        $"shuttle {i} failed to dock on flush 4-dock bay");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    [Description("processes a queue of 20 arrivals shuttles through 4 flush docks concurrently without failsafe")]
    public async Task TwentyArrivalsQueueThroughputAcrossFourFlushDocks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var shuttleSystem = server.System<ShuttleSystem>();
        var map = await pair.CreateTestMap();

        const int totalShuttles = 20;
        var shuttles = new List<EntityUid>(totalShuttles);
        var dockedShuttles = new HashSet<EntityUid>();
        var maxConcurrentDocked = 0;
        var startTime = TimeSpan.Zero;
        var station = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(map.Grid);
            station = MakeFlushFourDockBay(pair, map.MapId);

            var poolMapUid = server.System<SharedMapSystem>().CreateMap(out var poolMapId);
            var pool = entMan.AddComponent<SunriseArrivalsPoolComponent>(poolMapUid);
            startTime = server.Timing.CurTime;

            for (var i = 0; i < totalShuttles; i++)
            {
                var shuttle = MakeDepartShuttle(pair, poolMapId, new Vector2(i * 14f, 0f));
                shuttles.Add(shuttle);

                var comp = entMan.AddComponent<SunriseArrivalsShuttleComponent>(shuttle);
                comp.Station = station;
                comp.State = SunriseArrivalsShuttleState.Queued;
                comp.SpawnTime = startTime;

                pool.Queue.Add(shuttle);
                shuttleSystem.FTLToCoordinates(
                    shuttle,
                    entMan.GetComponent<ShuttleComponent>(shuttle),
                    new EntityCoordinates(poolMapUid, new Vector2(i * 14f, 0f)),
                    Angle.Zero,
                    startupTime: 0f,
                    hyperspaceTime: 3600f);
            }
        });

        var allDeleted = false;
        for (var tick = 0; tick < 3000; tick += TicksPerPoll)
        {
            await server.WaitRunTicks(TicksPerPoll);

            await server.WaitAssertion(() =>
            {
                var currentDocked = 0;
                var remaining = 0;
                foreach (var shuttle in shuttles)
                {
                    if (entMan.Deleted(shuttle))
                        continue;

                    remaining++;
                    if (entMan.TryGetComponent<SunriseArrivalsShuttleComponent>(shuttle, out var arrivals) &&
                        arrivals.State == SunriseArrivalsShuttleState.Docked)
                    {
                        dockedShuttles.Add(shuttle);
                        currentDocked++;
                    }
                }

                if (currentDocked > maxConcurrentDocked)
                    maxConcurrentDocked = currentDocked;

                allDeleted = remaining == 0;
            });

            if (allDeleted)
                break;
        }

        await server.WaitAssertion(() =>
        {
            var elapsed = server.Timing.CurTime - startTime;
            Assert.Multiple(() =>
            {
                Assert.That(allDeleted, Is.True, "not all 20 arrivals shuttles completed their lifecycle");
                Assert.That(dockedShuttles.Count, Is.EqualTo(totalShuttles),
                    $"only {dockedShuttles.Count}/{totalShuttles} shuttles actually docked");
                Assert.That(maxConcurrentDocked, Is.EqualTo(4),
                    $"expected all 4 flush docks to be used concurrently, got {maxConcurrentDocked}");
                Assert.That(elapsed, Is.LessThan(TimeSpan.FromSeconds(100)),
                    $"20-shuttle queue took too long ({elapsed.TotalSeconds:F1}s)");
            });
        });

        await pair.CleanReturnAsync();
    }

    private static void Reserve(IEntityManager entMan, EntityUid shuttle, DockingConfig config)
    {
        foreach (var (_, dock, _, _) in config.Docks)
        {
            var reservation = entMan.EnsureComponent<FtlReservationComponent>(dock);
            reservation.ReservedBy = shuttle;
            reservation.Area = config.Area;
        }
    }

    private static bool SharesTargetDock(DockingConfig first, DockingConfig second)
    {
        foreach (var firstDock in first.Docks)
        {
            foreach (var secondDock in second.Docks)
            {
                if (firstDock.DockBUid == secondDock.DockBUid)
                    return true;
            }
        }

        return false;
    }

    private static bool HasOverlappingArea(DockingConfig first, DockingConfig second)
    {
        return Box2.Area(first.Area.Intersect(second.Area)) > 0f;
    }

    private static EntityUid MakeStation(TestPair pair, MapId mapId, int width, params int[] docks)
    {
        var server = pair.Server;
        var map = server.System<SharedMapSystem>();
        var station = map.CreateGridEntity(mapId);

        // - is tile; + is dock
        // --+--+-- width 8 docks 2, 5
        // --+-------+--- width 14 docks 2, 10.
        for (var x = 0; x < width; x++)
        {
            map.SetTile(station.Owner, station.Comp, new Vector2i(x, 0), new Tile(1));
        }

        foreach (var dock in docks)
        {
            server.EntMan.SpawnEntity("AirlockShuttle", new EntityCoordinates(station.Owner, dock, 0f));
        }

        return station.Owner;
    }

    private static EntityUid MakeShuttle(TestPair pair, MapId mapId, Vector2 position)
    {
        var server = pair.Server;
        var map = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var shuttle = map.CreateGridEntity(mapId);

        // shuttle preview
        // #####
        // #####
        // ##+##
        for (var x = -2; x <= 2; x++)
        {
            for (var y = 0; y < 3; y++)
            {
                map.SetTile(shuttle.Owner, shuttle.Comp, new Vector2i(x, y), new Tile(1));
            }
        }

        transform.SetLocalPosition(shuttle.Owner, position);
        server.EntMan.SpawnEntity("AirlockShuttle", new EntityCoordinates(shuttle.Owner, 0f, 0f));
        return shuttle.Owner;
    }

    private static EntityUid MakeFlushFourDockBay(TestPair pair, MapId mapId)
    {
        var server = pair.Server;
        var map = server.System<SharedMapSystem>();
        var station = map.CreateGridEntity(mapId);

        var tiles = new List<(Vector2i, Tile)>();
        for (var y = -5; y <= 12; y++)
        {
            tiles.Add((new Vector2i(0, y), new Tile(1)));
            tiles.Add((new Vector2i(10, y), new Tile(1)));
        }

        for (var x = 1; x <= 9; x++)
        {
            tiles.Add((new Vector2i(x, -5), new Tile(1)));
            tiles.Add((new Vector2i(x, 12), new Tile(1)));
        }

        map.SetTiles(station.Owner, station.Comp, tiles);

        SpawnFlushDock(server.EntMan, station.Owner, new Vector2(0.5f, 7.5f), new Angle(MathF.PI / 2f));
        SpawnFlushDock(server.EntMan, station.Owner, new Vector2(0.5f, 0.5f), new Angle(MathF.PI / 2f));
        SpawnFlushDock(server.EntMan, station.Owner, new Vector2(10.5f, 7.5f), new Angle(-MathF.PI / 2f));
        SpawnFlushDock(server.EntMan, station.Owner, new Vector2(10.5f, 0.5f), new Angle(-MathF.PI / 2f));

        var stationData = server.EntMan.EnsureComponent<StationDataComponent>(station.Owner);
        server.System<StationSystem>().AddGridToStation(station.Owner, station.Owner, station.Comp, stationData);

        return station.Owner;
    }

    private static void SpawnFlushDock(IEntityManager entMan, EntityUid gridUid, Vector2 pos, Angle rot)
    {
        var dock = entMan.SpawnEntity("AirlockShuttle", new EntityCoordinates(gridUid, pos));
        entMan.GetComponent<TransformComponent>(dock).LocalRotation = rot;
        var prio = entMan.EnsureComponent<PriorityDockComponent>(dock);
        prio.Tag = "DockArrivals";
    }

    private static EntityUid MakeDepartShuttle(TestPair pair, MapId mapId, Vector2 position)
    {
        var server = pair.Server;
        var map = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var shuttle = map.CreateGridEntity(mapId);

        var tiles = new List<(Vector2i, Tile)>();
        for (var x = -2; x <= 1; x++)
        {
            for (var y = -4; y <= 2; y++)
            {
                tiles.Add((new Vector2i(x, y), new Tile(1)));
            }
        }

        map.SetTiles(shuttle.Owner, shuttle.Comp, tiles);

        transform.SetLocalPosition(shuttle.Owner, position);
        var dock = server.EntMan.SpawnEntity("AirlockShuttle", new EntityCoordinates(shuttle.Owner, 1.5f, -0.5f));
        server.EntMan.GetComponent<TransformComponent>(dock).LocalRotation = new Angle(MathF.PI / 2f);
        return shuttle.Owner;
    }

    private static EntityUid GetShuttleDock(IEntityManager entMan, EntityUid shuttle)
    {
        var query = entMan.EntityQueryEnumerator<DockingComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var transform))
        {
            if (transform.GridUid == shuttle)
                return uid;
        }

        return EntityUid.Invalid;
    }

    private static async Task WaitForLanding(TestPair pair, params EntityUid[] shuttles)
    {
        var entMan = pair.Server.EntMan;

        for (var i = 0; i < LandingTickBudget; i += TicksPerPoll)
        {
            await pair.Server.WaitRunTicks(TicksPerPoll);

            var landed = true;
            foreach (var shuttle in shuttles)
            {
                if (entMan.TryGetComponent<FTLComponent>(shuttle, out var ftl) &&
                    ftl.State is not (FTLState.Cooldown or FTLState.Available))
                {
                    landed = false;
                    break;
                }
            }

            if (landed)
                return;
        }

        Assert.Fail("shuttles never finished FTL");
    }
}
