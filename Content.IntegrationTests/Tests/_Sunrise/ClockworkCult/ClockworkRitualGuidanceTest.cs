using System;
using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.RadialSelector;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Waypointer;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkRitualGuidanceTest
{
    private static readonly ProtoId<WaypointerPrototype> RiftWaypointer = "DragonRiftWaypointer";

    [TestCase(false)]
    [TestCase(true)]
    public async Task ExplicitRitualRuleKeepsItsOwnRadius(bool refreshZones)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var replacementMap = await pair.CreateTestMap();
        EntityUid firstRule = default, secondRule = default, user = default;
        EntityCoordinates zone = default;
        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var tiles = server.ResolveDependency<ITileDefinitionManager>();
            ClockworkTestSetup.EnsureFloor(maps, tiles, replacementMap.Grid, replacementMap.GridCoords, 3);
            var station = em.SpawnEntity(null, replacementMap.GridCoords);
            var data = em.EnsureComponent<Content.Shared.Station.Components.StationDataComponent>(station);
            server.System<Content.Server.Station.Systems.StationSystem>()
                .AddGridToStation(station, replacementMap.Grid, replacementMap.Grid.Comp, data);

            var gridUid = em.SpawnEntity("SunriseTestRitualGridOne",
                new EntityCoordinates(replacementMap.MapUid, new Vector2(100, 100)));
            var grid = em.GetComponent<MapGridComponent>(gridUid);
            maps.SetTile(gridUid, grid, new Vector2i(5, 0), new Tile(tiles["Plating"].TileId));
            zone = maps.GridTileToLocal(gridUid, grid, Vector2i.Zero);
            var userCoords = maps.GridTileToLocal(gridUid, grid, new Vector2i(5, 0));

            var ticker = server.System<GameTicker>();
            firstRule = ticker.AddGameRule((EntProtoId) "ClockworkCult");
            ticker.StartGameRule(firstRule);
            var first = em.GetComponent<ClockworkCultRuleComponent>(firstRule);
            first.RitualZoneRadius = 1;
            first.NextUpdateTime = TimeSpan.MaxValue;
            secondRule = ticker.AddGameRule((EntProtoId) "ClockworkCult");
            ticker.StartGameRule(secondRule);
            var second = em.GetComponent<ClockworkCultRuleComponent>(secondRule);
            second.Stage = ClockworkCultStage.NeedHeart;
            second.RitualZoneRadius = 6;
            second.NextUpdateTime = TimeSpan.MaxValue;
            second.RitualZones.Clear();
            second.RitualZones.Add(("Собственная зона", zone));
            user = em.SpawnEntity("MobHuman", userCoords);
            server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false, rule: second);
            var guidance = em.AddComponent<ClockworkRitualGuidanceComponent>(user);
            guidance.Rule = secondRule;
            guidance.ZoneIndex = 0;
            guidance.ExpiresAt = server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromSeconds(30);
        });
        await server.WaitAssertion(() =>
        {
            var rules = server.System<ClockworkCultRuleSystem>();
            Assert.That(rules.GetRule(), Is.SameAs(em.GetComponent<ClockworkCultRuleComponent>(firstRule)));
            Assert.That(rules.IsRitualZoneAvailable(zone, em.GetComponent<ClockworkCultRuleComponent>(firstRule)), Is.False);
            Assert.That(rules.IsRitualZoneAvailable(zone, em.GetComponent<ClockworkCultRuleComponent>(secondRule)), Is.True);
        });
        await server.WaitPost(() =>
        {
            if (refreshZones)
                server.System<ClockworkCultRuleSystem>().RefreshRitualZones(em.GetComponent<ClockworkCultRuleComponent>(secondRule));
            server.System<ClockworkRitualGuidanceSystem>().Update(0);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<ClockworkCultRuleComponent>(secondRule).RitualZones[0].Coords, Is.EqualTo(zone));
            Assert.That(em.GetComponent<ClockworkRitualGuidanceComponent>(user).State,
                Is.EqualTo(ClockworkRitualGuidanceState.InsideZone));
        });
        await server.WaitPost(() =>
        {
            EndRule(em, secondRule);
            EndRule(em, firstRule);
        });
        await pair.CleanReturnAsync();
    }

    [TestPrototypes]
    private const string BoundaryPrototypes = """
- type: entity
  id: SunriseTestRitualGridOne
  components:
  - type: MapGrid
    tileSize: 1
  - type: Physics
  - type: Fixtures

- type: entity
  id: SunriseTestRitualGridTwo
  components:
  - type: MapGrid
    tileSize: 2
  - type: Physics
  - type: Fixtures
""";

    [TestCase("SunriseTestRitualGridOne", 5.99f, true)]
    [TestCase("SunriseTestRitualGridOne", 6f, true)]
    [TestCase("SunriseTestRitualGridOne", 6.01f, false)]
    [TestCase("SunriseTestRitualGridTwo", 5.99f, true)]
    [TestCase("SunriseTestRitualGridTwo", 6f, true)]
    [TestCase("SunriseTestRitualGridTwo", 6.01f, false)]
    public async Task RitualRadiusAgreesAcrossTileSizes(string gridPrototype, float distance, bool inside)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var scene = await ClockworkTestSetup.Post(server, () =>
        {
            var gridUid = em.SpawnEntity(gridPrototype, new EntityCoordinates(map.MapUid, Vector2.Zero));
            var grid = new Entity<MapGridComponent>(gridUid, em.GetComponent<MapGridComponent>(gridUid));
            var coords = new EntityCoordinates(gridUid, Vector2.Zero);
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), grid, coords, 35);
            return Prepare(em, coords);
        });
        EntityUid altar = default, shard = default;
        string token = "";
        await server.WaitPost(() =>
        {
            var transform = server.System<SharedTransformSystem>();
            var rule = em.GetComponent<ClockworkCultRuleComponent>(scene.Rule);
            rule.RitualZoneRadius = 6;
            altar = em.SpawnEntity("SunriseAltarCredence", scene.Zone);
            if (!em.GetComponent<TransformComponent>(altar).Anchored)
                transform.AnchorEntity(altar);
            var altarCoords = em.GetComponent<TransformComponent>(altar).Coordinates;
            transform.SetCoordinates(scene.User, altarCoords);
            shard = em.SpawnEntity("SunriseStrangeShard", altarCoords);
            server.System<SharedHandsSystem>().TryPickupAnyHand(scene.User, shard);
            rule.RitualZones[0] = ("Граница", altarCoords.Offset(new Vector2(-distance, 0)));
            server.System<ClockworkRitualGuidanceSystem>().TryOpenMenu((scene.Slab, null), scene.User);
            server.System<SharedUserInterfaceSystem>().TryGetUiState<RadialSelectorBuiState>(
                scene.Slab, ClockworkMagicUiKey.RitualGuidance, out var state);
            token = state!.PersonalEntries[em.GetNetEntity(scene.User)].Single().Id;
        });
        await ClockworkTestSetup.AssertPost(server, () =>
            server.System<ClockworkRitualGuidanceSystem>().TrySelectZone((scene.Slab, null), scene.User, token), Is.True);
        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() =>
        {
            var rule = em.GetComponent<ClockworkCultRuleComponent>(scene.Rule);
            Assert.That(server.System<ClockworkCultRuleSystem>().IsRitualZoneAvailable(rule.RitualZones[0].Coords), Is.True);
            Assert.That(em.GetComponent<ClockworkRitualGuidanceComponent>(scene.User).State,
                Is.EqualTo(inside ? ClockworkRitualGuidanceState.InsideZone : ClockworkRitualGuidanceState.Tracking));
            Assert.That(server.System<HeartOfRatvarSystem>().CanSummonHeartOnAltar(
                (altar, em.GetComponent<ClockworkAltarComponent>(altar)), shard, scene.User, quiet: true), Is.EqualTo(inside));
        });
        await ClockworkTestSetup.AssertPost(server, () =>
            server.System<HeartOfRatvarSystem>().TryCompleteSummonHeartWithShard(altar, shard, scene.User), Is.EqualTo(inside));
        await server.WaitAssertion(() => Assert.That(
            em.GetComponent<ClockworkCultRuleComponent>(scene.Rule).ActiveHeart.HasValue, Is.EqualTo(inside)));
        await server.WaitPost(() => EndRule(em, scene.Rule));
        await pair.CleanReturnAsync();
    }

    [TestCase("SunriseTestRitualGridOne", 5.99f, true)]
    [TestCase("SunriseTestRitualGridOne", 6f, true)]
    [TestCase("SunriseTestRitualGridOne", 6.01f, false)]
    [TestCase("SunriseTestRitualGridTwo", 5.99f, true)]
    [TestCase("SunriseTestRitualGridTwo", 6f, true)]
    [TestCase("SunriseTestRitualGridTwo", 6.01f, false)]
    public async Task RitualZoneAvailabilityUsesWorldDistance(string gridPrototype, float distance, bool available)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid ruleUid = default;
        EntityCoordinates zone = default;
        await server.WaitPost(() =>
        {
            var gridUid = em.SpawnEntity(gridPrototype, new EntityCoordinates(map.MapUid, new Vector2(100, 100)));
            var grid = em.GetComponent<MapGridComponent>(gridUid);
            var maps = server.System<SharedMapSystem>();
            maps.SetTile(gridUid, grid, Vector2i.Zero,
                new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId));
            zone = maps.GridTileToLocal(gridUid, grid, Vector2i.Zero).Offset(new Vector2(-distance, 0));
            ruleUid = server.System<GameTicker>().AddGameRule((EntProtoId) "ClockworkCult");
            server.System<GameTicker>().StartGameRule(ruleUid);
            em.GetComponent<ClockworkCultRuleComponent>(ruleUid).RitualZoneRadius = 6;
        });
        await server.WaitAssertion(() => Assert.That(
            server.System<ClockworkCultRuleSystem>().IsRitualZoneAvailable(zone,
                em.GetComponent<ClockworkCultRuleComponent>(ruleUid)), Is.EqualTo(available)));
        await server.WaitPost(() => EndRule(em, ruleUid));
        await pair.CleanReturnAsync();
    }



    [Test]
    public async Task UpstreamWaypointerPrototypesLoadOnBothSides()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(pair.Server.ProtoMan.TryIndex<WaypointerPrototype>(RiftWaypointer, out var prototype), Is.True);
            Assert.That(prototype!.TrackedComponents, Has.Count.EqualTo(1));
        });
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(pair.Client.ProtoMan.TryIndex<WaypointerPrototype>(RiftWaypointer, out var prototype), Is.True);
            Assert.That(prototype!.TrackedComponents, Has.Count.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(30)]
    [TestCase(5)]
    public async Task SelectedZoneConsumesChargeAndExpiresAfterConfiguredDuration(int duration)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(server.EntMan, map.GridCoords));
        var system = server.System<ClockworkRitualGuidanceSystem>();
        await server.WaitPost(() => server.EntMan.GetComponent<ClockworkSlabComponent>(scene.Slab).GuidanceDuration = TimeSpan.FromSeconds(duration));
        await ClockworkTestSetup.AssertPost(server, () => system.TrySelectZone((scene.Slab, null), scene.User, scene.Token), Is.True);
        TimeSpan expires = default;
        await server.WaitAssertion(() =>
        {
            var comp = server.EntMan.GetComponent<ClockworkRitualGuidanceComponent>(scene.User);
            expires = comp.ExpiresAt;
            Assert.That(expires - server.ResolveDependency<IGameTiming>().CurTime, Is.EqualTo(TimeSpan.FromSeconds(duration)));
            Assert.That(comp.State, Is.EqualTo(ClockworkRitualGuidanceState.Tracking));
            Assert.That(server.EntMan.HasComponent<ActiveItemEnchantComponent>(scene.Slab), Is.False);
        });
        await pair.RunSeconds(duration - 1);
        await server.WaitAssertion(() => Assert.That(server.EntMan.HasComponent<ClockworkRitualGuidanceComponent>(scene.User), Is.True));
        await pair.RunSeconds(1.1f);
        await server.WaitAssertion(() => Assert.That(server.EntMan.HasComponent<ClockworkRitualGuidanceComponent>(scene.User), Is.False));
        await server.WaitPost(() => EndRule(server.EntMan, scene.Rule));
        await pair.CleanReturnAsync();
    }

    [TestCase("forged")]
    [TestCase("dropped")]
    [TestCase("stale")]
    [TestCase("cancelled")]
    [TestCase("stage")]
    [TestCase("outsider")]
    public async Task InvalidSelectionDoesNotConsumeCharge(string reason)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(em, map.GridCoords));
        await server.WaitPost(() =>
        {
            switch (reason)
            {
                case "dropped":
                    server.System<SharedHandsSystem>().TryDrop(scene.User, scene.Slab);
                    break;
                case "stale":
                    em.GetComponent<ClockworkCultRuleComponent>(scene.Rule).RitualZones[0] = ("Другая зона", map.GridCoords);
                    break;
                case "cancelled":
                    server.System<SharedUserInterfaceSystem>().CloseUi(scene.Slab, ClockworkMagicUiKey.RitualGuidance, scene.User);
                    break;
                case "stage":
                    em.GetComponent<ClockworkCultRuleComponent>(scene.Rule).Stage = ClockworkCultStage.DemandsPower;
                    break;
                case "outsider":
                    em.RemoveComponent<ClockworkCultistComponent>(scene.User);
                    break;
            }
        });
        await ClockworkTestSetup.AssertPost(server,
            () => server.System<ClockworkRitualGuidanceSystem>().TrySelectZone((scene.Slab, null), scene.User,
                reason == "forged" ? "forged" : scene.Token), Is.False);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<ActiveItemEnchantComponent>(scene.Slab).RemainingCharges, Is.EqualTo(1));
            Assert.That(em.HasComponent<ClockworkRitualGuidanceComponent>(scene.User), Is.False);
        });
        await server.WaitPost(() => EndRule(em, scene.Rule));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GuidanceTracksReplacementAndZoneBoundaryWithoutExtendingLifetime()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var other = await pair.CreateTestMap();
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(em, map.GridCoords));
        await ClockworkTestSetup.AssertPost(server,
            () => server.System<ClockworkRitualGuidanceSystem>().TrySelectZone((scene.Slab, null), scene.User, scene.Token), Is.True);
        TimeSpan expires = default;
        await server.WaitPost(() =>
        {
            expires = em.GetComponent<ClockworkRitualGuidanceComponent>(scene.User).ExpiresAt;
            server.System<SharedTransformSystem>().SetCoordinates(scene.User, scene.Zone.Offset(new Vector2(10, 0)));
        });
        await pair.RunSeconds(0.3f);
        // Призыв и указатель включают точную границу настроенного радиуса.
        await server.WaitAssertion(() => Assert.That(em.GetComponent<ClockworkRitualGuidanceComponent>(scene.User).State,
            Is.EqualTo(ClockworkRitualGuidanceState.InsideZone)));
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(scene.User, scene.Zone.Offset(new Vector2(9.9f, 0))));
        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() => Assert.That(em.GetComponent<ClockworkRitualGuidanceComponent>(scene.User).State,
            Is.EqualTo(ClockworkRitualGuidanceState.InsideZone)));
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(scene.User, scene.Zone.Offset(new Vector2(10.1f, 0))));
        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() => Assert.That(em.GetComponent<ClockworkRitualGuidanceComponent>(scene.User).State,
            Is.EqualTo(ClockworkRitualGuidanceState.Tracking)));
        await server.WaitPost(() =>
        {
            var rule = em.GetComponent<ClockworkCultRuleComponent>(scene.Rule);
            rule.RitualZones[0] = ("Замена", other.GridCoords);
        });
        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() =>
        {
            var comp = em.GetComponent<ClockworkRitualGuidanceComponent>(scene.User);
            Assert.That(comp.State, Is.EqualTo(ClockworkRitualGuidanceState.OtherMap));
            Assert.That(comp.Target.MapId, Is.EqualTo(other.MapId));
            Assert.That(comp.ExpiresAt, Is.EqualTo(expires));
        });
        await server.WaitPost(() =>
        {
            em.DeleteEntity(other.Grid);
        });
        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() => Assert.That(em.GetComponent<ClockworkRitualGuidanceComponent>(scene.User).State,
            Is.EqualTo(ClockworkRitualGuidanceState.Unavailable)));
        await server.WaitPost(() =>
        {
            EndRule(em, scene.Rule);
            em.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GuidanceStateIsSentOnlyToItsOwner()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(em, map.GridCoords));
        NetEntity owner = default;
        NetEntity witness = default;
        await server.WaitPost(() =>
        {
            server.PlayerMan.SetAttachedEntity(pair.Player!, scene.User);
            owner = em.GetNetEntity(scene.User);
            var stranger = em.SpawnEntity("MobHuman", map.GridCoords);
            witness = em.GetNetEntity(stranger);
            em.System<ClockworkCultistSystem>().TryConvertCultist(stranger, giveConversionItem: false,
                rule: em.GetComponent<ClockworkCultRuleComponent>(scene.Rule));
            var hidden = em.AddComponent<ClockworkRitualGuidanceComponent>(stranger);
            hidden.Rule = scene.Rule;
            hidden.ExpiresAt = server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromSeconds(30);
        });
        await ClockworkTestSetup.AssertPost(server,
            () => server.System<ClockworkRitualGuidanceSystem>().TrySelectZone((scene.Slab, null), scene.User, scene.Token), Is.True);
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<ClockworkRitualGuidanceComponent>(em.GetEntity(witness)), Is.True));
        await pair.Client.WaitAssertion(() =>
        {
            var clientEm = pair.Client.EntMan;
            Assert.That(clientEm.GetComponent<ClockworkRitualGuidanceComponent>(clientEm.GetEntity(owner)).State,
                Is.EqualTo(ClockworkRitualGuidanceState.Tracking));
            Assert.That(clientEm.HasComponent<ClockworkRitualGuidanceComponent>(clientEm.GetEntity(witness)), Is.False);
        });
        await server.WaitPost(() => EndRule(em, scene.Rule));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReapplicationReplacesTimerAndStageEndRemovesGuidance()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(em, map.GridCoords));
        var system = server.System<ClockworkRitualGuidanceSystem>();
        await ClockworkTestSetup.AssertPost(server, () => system.TrySelectZone((scene.Slab, null), scene.User, scene.Token), Is.True);
        var oldDeadline = await ClockworkTestSetup.Post(server,
            () => em.GetComponent<ClockworkRitualGuidanceComponent>(scene.User).ExpiresAt);
        await pair.RunSeconds(1);
        var token = await ClockworkTestSetup.Post(server, () =>
        {
            em.System<ClockworkItemEnchantSystem>().TryApplyEnchant((scene.Slab, em.GetComponent<EnchantableItemComponent>(scene.Slab)),
                "SunriseClockworkEnchantSlabRitualGuidance", scene.User);
            system.TryOpenMenu((scene.Slab, null), scene.User);
            em.System<SharedUserInterfaceSystem>().TryGetUiState<RadialSelectorBuiState>(scene.Slab,
                ClockworkMagicUiKey.RitualGuidance, out var state);
            return state!.PersonalEntries[em.GetNetEntity(scene.User)].Single().Id;
        });
        await ClockworkTestSetup.AssertPost(server, () => system.TrySelectZone((scene.Slab, null), scene.User, token), Is.True);
        await server.WaitAssertion(() => Assert.That(em.GetComponent<ClockworkRitualGuidanceComponent>(scene.User).ExpiresAt,
            Is.GreaterThan(oldDeadline)));
        await server.WaitPost(() => em.GetComponent<ClockworkCultRuleComponent>(scene.Rule).Stage = ClockworkCultStage.BreakSeals);
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<ClockworkRitualGuidanceComponent>(scene.User), Is.False));
        await server.WaitPost(() => EndRule(em, scene.Rule));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GuidanceFollowsTranslatedAndRotatedGrid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(em, map.GridCoords));
        await ClockworkTestSetup.AssertPost(server,
            () => server.System<ClockworkRitualGuidanceSystem>().TrySelectZone((scene.Slab, null), scene.User, scene.Token), Is.True);
        var position = new Vector2(100, 200);
        var rotation = Angle.FromDegrees(90);
        await server.WaitPost(() =>
        {
            var transform = server.System<SharedTransformSystem>();
            transform.SetWorldPosition(map.Grid, position);
            transform.SetLocalRotation(map.Grid, rotation);
        });
        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() =>
        {
            var guidance = em.GetComponent<ClockworkRitualGuidanceComponent>(scene.User);
            var expected = position + rotation.RotateVec(scene.Zone.Position);
            Assert.That(Vector2.Distance(guidance.Target.Position, expected), Is.LessThan(0.01f));
            Assert.That(guidance.State, Is.EqualTo(ClockworkRitualGuidanceState.Tracking));
        });
        await server.WaitPost(() => EndRule(em, scene.Rule));
        await pair.CleanReturnAsync();
    }

    private static Scene Prepare(IEntityManager em, EntityCoordinates coords)
    {
        var maps = em.System<SharedMapSystem>();
        var grid = new Entity<MapGridComponent>(coords.EntityId, em.GetComponent<MapGridComponent>(coords.EntityId));
        var tiles = IoCManager.Resolve<ITileDefinitionManager>();
        var zone = coords.Offset(new Vector2(25, 0));
        ClockworkTestSetup.EnsureFloor(maps, tiles, grid, zone, 2);
        var origin = maps.CoordinatesToTile(grid, grid.Comp, coords);
        for (var i = 0; i <= 27; i++)
            maps.SetTile(grid, origin + new Vector2i(i, 0), new Tile(tiles["Plating"].TileId));
        var ticker = em.System<GameTicker>();
        var ruleUid = ticker.AddGameRule((EntProtoId) "ClockworkCult");
        ticker.StartGameRule(ruleUid);
        var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
        rule.Stage = ClockworkCultStage.NeedHeart;
        rule.RitualZones.Clear();
        rule.RitualZones.Add(("Цель", zone));
        var user = em.SpawnEntity("MobHuman", coords);
        em.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false, rule: rule);
        var slab = em.SpawnEntity("SunriseClockworkSlab", coords);
        em.System<SharedHandsSystem>().TryPickupAnyHand(user, slab);
        em.System<ClockworkItemEnchantSystem>().TryApplyEnchant((slab, em.GetComponent<EnchantableItemComponent>(slab)),
            "SunriseClockworkEnchantSlabRitualGuidance", user);
        em.System<ClockworkRitualGuidanceSystem>().TryOpenMenu((slab, null), user);
        em.System<SharedUserInterfaceSystem>().TryGetUiState<RadialSelectorBuiState>(slab, ClockworkMagicUiKey.RitualGuidance, out var state);
        var token = state!.PersonalEntries[em.GetNetEntity(user)].Single().Id;
        return new Scene(ruleUid, user, slab, zone, token);
    }

    private static void EndRule(IEntityManager em, EntityUid rule)
    {
        em.System<GameTicker>().EndGameRule(rule);
        em.DeleteEntity(rule);
    }

    private sealed record Scene(EntityUid Rule, EntityUid User, EntityUid Slab, EntityCoordinates Zone, string Token);

    [Test]
    public async Task SlabCanPrepareRitualGuidanceEnchant()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid ruleUid = default;
        EntityUid user = default;
        EntityUid slab = default;
        await server.WaitPost(() =>
        {
            var em = server.EntMan;
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule((EntProtoId) "ClockworkCult");
            ticker.StartGameRule(ruleUid);
            var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            rule.Stage = ClockworkCultStage.NeedHeart;
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false, rule: rule);
            slab = em.SpawnEntity("SunriseClockworkSlab", map.GridCoords);
            server.System<SharedHandsSystem>().TryPickupAnyHand(user, slab);
        });
        await ClockworkTestSetup.AssertPost(server,
            () => server.System<ClockworkItemEnchantSystem>().TryApplyEnchant(
                (slab, server.EntMan.GetComponent<EnchantableItemComponent>(slab)),
                "SunriseClockworkEnchantSlabRitualGuidance", user), Is.True);
        await server.WaitPost(() =>
        {
            server.System<GameTicker>().EndGameRule(ruleUid);
            server.EntMan.DeleteEntity(ruleUid);
        });
        await pair.CleanReturnAsync();
    }
}
