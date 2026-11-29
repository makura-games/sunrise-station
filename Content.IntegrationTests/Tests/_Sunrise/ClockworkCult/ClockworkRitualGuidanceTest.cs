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

    [Test]
    public async Task SelectedZoneConsumesChargeAndExpiresAfterThirtySeconds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(server.EntMan, map.GridCoords));
        var system = server.System<ClockworkRitualGuidanceSystem>();
        await ClockworkTestSetup.AssertPost(server, () => system.TrySelectZone((scene.Slab, null), scene.User, scene.Token), Is.True);
        TimeSpan expires = default;
        await server.WaitAssertion(() =>
        {
            var comp = server.EntMan.GetComponent<ClockworkRitualGuidanceComponent>(scene.User);
            expires = comp.ExpiresAt;
            Assert.That(expires - server.ResolveDependency<IGameTiming>().CurTime, Is.EqualTo(TimeSpan.FromSeconds(30)));
            Assert.That(comp.State, Is.EqualTo(ClockworkRitualGuidanceState.Tracking));
            Assert.That(server.EntMan.HasComponent<ActiveItemEnchantComponent>(scene.Slab), Is.False);
        });
        await pair.RunSeconds(29);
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
        // Алтарь использует InRange: ровно 10 м ещё снаружи, меньше 10 м — внутри.
        await server.WaitAssertion(() => Assert.That(em.GetComponent<ClockworkRitualGuidanceComponent>(scene.User).State,
            Is.EqualTo(ClockworkRitualGuidanceState.Tracking)));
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
