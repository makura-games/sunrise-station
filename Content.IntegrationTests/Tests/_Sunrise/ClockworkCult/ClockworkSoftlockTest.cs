using System.Collections.Generic;
using System.Numerics;
using System.Linq;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.RadialConstruction;
using Content.Shared.Destructible;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Station.Components;
using Content.Shared.Warps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkSoftlockTest
{
    [Test]
    public async Task EmptyAreaSnapshotRetriesAfterWarpPointsAppear()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var policy = server.System<ClockworkConstructionPolicySystem>();
        await server.WaitAssertion(() => Assert.That(policy.GetAreaSnapshot(map.Grid), Is.Empty));
        EntityUid marker = default;
        await server.WaitPost(() => marker = em.SpawnEntity("WarpPoint", map.GridCoords));
        await server.WaitAssertion(() => Assert.That(policy.GetAreaSnapshot(map.Grid), Is.Empty));
        await server.WaitPost(() => em.GetComponent<WarpPointComponent>(marker).Location = "location-beacon");
        await server.WaitAssertion(() =>
            Assert.That(policy.GetAreaSnapshot(map.Grid).Select(a => a.Name),
                Is.EquivalentTo(new[] { "location-beacon" })));
        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task LateNamedAreasReplaceAvailableSectorZones(bool otherGrid)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var replacement = await pair.CreateTestMap();
        var namedMap = otherGrid ? replacement : map;
        EntityUid ruleUid = default;
        EntityUid station = default;
        ClockworkCultRuleComponent rule = default!;
        await server.WaitPost(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 6);
            station = em.SpawnEntity(null, map.MapCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule((EntProtoId) "ClockworkCult");
            ticker.StartGameRule(ruleUid);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            rule.Stage = ClockworkCultStage.NeedHeart;
        });
        await server.WaitAssertion(() => Assert.That(rule.RitualZones, Is.Not.Empty));
        await server.WaitPost(() =>
        {
            if (otherGrid)
            {
                ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                    server.ResolveDependency<ITileDefinitionManager>(), namedMap.Grid, namedMap.GridCoords, 6);
                server.System<StationSystem>().AddGridToStation(station, namedMap.Grid);
            }
            for (var i = -1; i <= 1; i++)
            {
                var marker = em.SpawnEntity("WarpPoint", namedMap.GridCoords.Offset(new Vector2(i * 3, 0)));
                em.GetComponent<WarpPointComponent>(marker).Location = $"Отсек {i}";
            }
            server.System<ClockworkCultRuleSystem>().RefreshRitualZones(rule);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(rule.RitualZones, Has.Count.EqualTo(3));
            Assert.That(rule.RitualZones.Select(z => z.Name),
                Is.EquivalentTo(new[] { "Отсек -1", "Отсек 0", "Отсек 1" }));
        });
        await server.WaitPost(() =>
        {
            server.System<GameTicker>().EndGameRule(ruleUid);
            em.DeleteEntity(ruleUid);
            em.DeleteEntity(replacement.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task InitialRitualZonesPreferLargestStationGrid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var main = await pair.CreateTestMap();
        var outpost = await pair.CreateTestMap();
        EntityUid ruleUid = default;
        ClockworkCultRuleComponent rule = default!;
        await server.WaitPost(() =>
        {
            var station = em.SpawnEntity(null, main.MapCoords);
            em.AddComponent<StationDataComponent>(station);
            var stations = server.System<StationSystem>();
            stations.AddGridToStation(station, main.Grid);
            stations.AddGridToStation(station, outpost.Grid);
            var maps = server.System<SharedMapSystem>();
            var tiles = server.ResolveDependency<ITileDefinitionManager>();
            ClockworkTestSetup.EnsureFloor(maps, tiles, main.Grid, main.GridCoords, 6);
            ClockworkTestSetup.EnsureFloor(maps, tiles, outpost.Grid, outpost.GridCoords, 2);
            foreach (var grid in new[] { main, outpost })
            for (var i = -1; i <= 1; i++)
            {
                var marker = em.SpawnEntity(null, grid.GridCoords.Offset(new Vector2(i * 3, 0)));
                em.AddComponent<WarpPointComponent>(marker).Location = $"Область {grid.Grid.Owner.Id} {i}";
            }
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule((EntProtoId) "ClockworkCult");
            ticker.StartGameRule(ruleUid);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(rule.RitualZones, Has.Count.EqualTo(3));
            Assert.That(rule.RitualZones.All(z => z.Coords.EntityId == main.Grid.Owner), Is.True);
        });
        await server.WaitPost(() =>
        {
            server.System<GameTicker>().EndGameRule(ruleUid);
            em.DeleteEntity(ruleUid);
            em.DeleteEntity(main.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GridSplitPreservesOldSnapshotAndReplacesDetachedRitualZone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var policy = server.System<ClockworkConstructionPolicySystem>();
        var rules = server.System<ClockworkCultRuleSystem>();
        var eastCoords = new EntityCoordinates(map.Grid, 30.5f, 0.5f);
        EntityUid eastMarker = default;
        EntityUid ruleUid = default;
        ClockworkCultRuleComponent rule = default!;
        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var tiles = server.ResolveDependency<ITileDefinitionManager>();
            ClockworkTestSetup.EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 4);
            ClockworkTestSetup.EnsureFloor(maps, tiles, map.Grid, eastCoords, 1);
            for (var x = 4; x <= 30; x++)
                maps.SetTile(map.Grid, new Vector2i(x, 0), new Tile(tiles["Plating"].TileId));
            var station = em.SpawnEntity(null, map.MapCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            var west = em.SpawnEntity(null, map.GridCoords);
            em.AddComponent<WarpPointComponent>(west).Location = "Запад";
            eastMarker = em.SpawnEntity(null, eastCoords);
            em.AddComponent<WarpPointComponent>(eastMarker).Location = "Восток";
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule((EntProtoId) "ClockworkCult");
            ticker.StartGameRule(ruleUid);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            rule.Stage = ClockworkCultStage.NeedHeart;
            rule.RitualZones.Clear();
            rule.RitualZones.Add(("Восток", eastCoords));
        });
        await pair.RunTicksSync(2);
        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            for (var x = 5; x < 29; x++)
                maps.SetTile(map.Grid, new Vector2i(x, 0), Tile.Empty);
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            var newGrid = em.GetComponent<TransformComponent>(eastMarker).GridUid;
            Assert.That(newGrid, Is.Not.Null.And.Not.EqualTo(map.Grid.Owner));
            Assert.That(policy.GetAreaSnapshot(map.Grid).Select(a => a.Name), Does.Contain("Восток"));
            Assert.That(policy.GetAreaSnapshot(newGrid!.Value).Select(a => a.Name), Is.EquivalentTo(new[] { "Восток" }));
            Assert.That(rules.IsRitualZoneAvailable(eastCoords), Is.False);
            Assert.That(rule.RitualZones[0].Name, Is.EqualTo("Запад"));
            Assert.That(rules.IsRitualZoneAvailable(rule.RitualZones[0].Coords), Is.True);
        });
        await server.WaitPost(() =>
        {
            server.System<GameTicker>().EndGameRule(ruleUid);
            em.DeleteEntity(ruleUid);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task BeaconAreasSurviveLostMarkersAndSupportUnmarkedGrids(bool unmarked)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var policy = server.System<ClockworkConstructionPolicySystem>();
        var radial = server.System<RadialConstructionSystem>();
        var first = new EntityCoordinates(map.Grid, -0.5f, 0.5f);
        var second = new EntityCoordinates(map.Grid, unmarked ? 0.5f : 20.5f, 0.5f);
        EntityUid beacon = default;
        EntityUid user = default;
        string originalArea = "";
        await server.WaitPost(() =>
        {
            var station = em.SpawnEntity(null, map.MapCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            var maps = server.System<SharedMapSystem>();
            var tiles = server.ResolveDependency<ITileDefinitionManager>();
            ClockworkTestSetup.EnsureFloor(maps, tiles, map.Grid, first, 1);
            ClockworkTestSetup.EnsureFloor(maps, tiles, map.Grid, second, 1);
            for (var x = -1; x <= 21; x++)
                maps.SetTile(map.Grid, new Vector2i(x, 0), new Tile(tiles["Plating"].TileId));
            var markers = new List<EntityUid>();
            if (!unmarked)
            {
                foreach (var coords in new[] { first, second })
                {
                    var marker = em.SpawnEntity(null, coords);
                    em.AddComponent<WarpPointComponent>(marker).Location = coords == first ? "Запад" : "Восток";
                    markers.Add(marker);
                }
            }
            policy.TryGetArea(first, out _, out originalArea);
            beacon = em.SpawnEntity("SunriseHeraldsBeacon", first);
            user = em.SpawnEntity("MobHuman", second);
            foreach (var marker in markers)
                em.DeleteEntity(marker);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(policy.TryGetArea(first, out _, out var area), Is.True);
            Assert.That(area, Is.EqualTo(originalArea));
            Assert.That(policy.TryGetArea(second, out _, out var other), Is.True);
            Assert.That(other, Is.Not.EqualTo(area));
            Assert.That(policy.IsActiveBeacon(beacon), Is.True);
        });
        await ClockworkTestSetup.AssertPost(server,
            () => radial.CanConstructByConstructionId(user, "SunriseHeraldsBeacon", quiet: true), Is.True);
        await server.WaitPost(() => em.SpawnEntity("SunriseHeraldsBeacon", second));
        await ClockworkTestSetup.AssertPost(server,
            () => radial.CanConstructByConstructionId(user, "SunriseHeraldsBeacon", quiet: true), Is.False);
        await server.WaitPost(() => em.DeleteEntity(beacon));
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(user, first));
        await ClockworkTestSetup.AssertPost(server,
            () => radial.CanConstructByConstructionId(user, "SunriseHeraldsBeacon", quiet: true), Is.True);
        await pair.CleanReturnAsync();
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task LostRitualZoneIsReplacedBeforeHeartConfirmation(bool deleteGrid, bool lostSnapshotPoint)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var lost = await pair.CreateTestMap();
        var replacement = await pair.CreateTestMap();
        EntityUid ruleUid = default;
        EntityUid altar = default;
        EntityUid shard = default;
        EntityUid user = default;
        ClockworkCultRuleComponent rule = default!;
        await server.WaitPost(() =>
        {
            var station = em.SpawnEntity(null, replacement.MapCoords);
            em.AddComponent<StationDataComponent>(station);
            var stations = server.System<StationSystem>();
            stations.AddGridToStation(station, lost.Grid);
            stations.AddGridToStation(station, replacement.Grid);
            var maps = server.System<SharedMapSystem>();
            var tiles = server.ResolveDependency<ITileDefinitionManager>();
            ClockworkTestSetup.EnsureFloor(maps, tiles, replacement.Grid, replacement.GridCoords, 3);
            var marker = em.SpawnEntity(null, lostSnapshotPoint
                ? new EntityCoordinates(replacement.Grid, 200, 200)
                : replacement.GridCoords);
            em.AddComponent<WarpPointComponent>(marker).Location = "location-beacon";
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule((EntProtoId) "ClockworkCult");
            ticker.StartGameRule(ruleUid);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            rule.Stage = ClockworkCultStage.NeedHeart;
            rule.RitualZones.Clear();
            rule.RitualZones.Add(("Утраченная зона", deleteGrid ? lost.GridCoords : new EntityCoordinates(lost.Grid, 100, 100)));
            rule.RitualZones.Add(("Сохранённая зона", new EntityCoordinates(replacement.Grid, 100, 100)));
            // Сохранённая зона должна содержать хотя бы один тайл, но не давать призыв у алтаря.
            for (var i = 0; i <= 100; i++)
            {
                maps.SetTile(replacement.Grid, new Vector2i(i, 0), new Tile(tiles["Plating"].TileId));
                maps.SetTile(replacement.Grid, new Vector2i(100, i), new Tile(tiles["Plating"].TileId));
            }
            user = em.SpawnEntity("MobHuman", replacement.GridCoords.Offset(new Vector2(0, 1)));
            server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false, rule: rule);
            altar = em.SpawnEntity("SunriseAltarCredence", replacement.GridCoords);
            shard = em.SpawnEntity("SunriseStrangeShard", replacement.GridCoords);
            server.System<SharedHandsSystem>().TryPickupAnyHand(user, shard);
            if (deleteGrid)
                em.DeleteEntity(lost.Grid);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<ClockworkCultRuleSystem>().GetRule(), Is.SameAs(rule));
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedHeart));
            Assert.That(server.System<SharedHandsSystem>().IsHolding(user, shard), Is.True);
            Assert.That(em.GetComponent<TransformComponent>(altar).Anchored, Is.True);
        });
        await ClockworkTestSetup.AssertPost(server,
            () => server.System<HeartOfRatvarSystem>().TryCompleteSummonHeartWithShard(altar, shard, user), Is.True);
        await server.WaitAssertion(() =>
        {
            Assert.That(rule.RitualZones[0].Name, Is.Not.EqualTo("Утраченная зона"));
            if (!lostSnapshotPoint)
                Assert.That(rule.RitualZones[0].Name, Is.EqualTo(Loc.GetString("location-beacon")));
            Assert.That(rule.RitualZones[1].Name, Is.EqualTo("Сохранённая зона"));
            Assert.That(rule.ActiveHeart, Is.Not.Null);
        });
        await server.WaitPost(() =>
        {
            server.System<GameTicker>().EndGameRule(ruleUid);
            em.DeleteEntity(ruleUid);
            em.DeleteEntity(lost.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DestroyedFabricatorReleasesTwoPerMapQuota()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var radial = server.System<RadialConstructionSystem>();
        EntityUid user = default;
        EntityUid fabricator = default;
        await server.WaitPost(() =>
        {
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            fabricator = em.SpawnEntity("SunriseCogscarabFabricator", map.GridCoords);
            em.SpawnEntity("SunriseCogscarabFabricator", map.GridCoords.Offset(new Vector2(1, 0)));
        });
        await ClockworkTestSetup.AssertPost(server,
            () => radial.CanConstructByConstructionId(user, "SunriseCogscarabFabricator", quiet: true), Is.False);
        await server.WaitPost(() => server.System<SharedDestructibleSystem>().DestroyEntity(fabricator));
        await pair.RunTicksSync(2);
        await ClockworkTestSetup.AssertPost(server,
            () => radial.CanConstructByConstructionId(user, "SunriseCogscarabFabricator", quiet: true), Is.True);
        await pair.CleanReturnAsync();
    }
}
