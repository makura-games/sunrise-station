using System;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.Mobs;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Actions.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Warps;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class CogscarabRechargeGuidanceTest
{
    private static readonly EntProtoId SearchAction = "SunriseActionCogscarabFindBeacon";

    [Test]
    public async Task RechargeSearchActionPrototypeIsAvailable()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() => Assert.That(pair.Server.ProtoMan.HasIndex(SearchAction), Is.True));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ManualSearchTogglesAndHasNoTimeLimit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(em, map.Grid));
        await ClockworkTestSetup.AssertPost(server,
            () => server.System<CogscarabSystem>().TryToggleRechargeGuidance((scene.Scarab, null)), Is.True);
        await server.WaitAssertion(() =>
        {
            var scarab = em.GetComponent<CogscarabComponent>(scene.Scarab);
            Assert.That(scarab.RechargeGuidanceAction, Is.Not.Null);
            Assert.That(em.GetComponent<MetaDataComponent>(scarab.RechargeGuidanceAction!.Value).EntityPrototype!.ID,
                Is.EqualTo(SearchAction.Id));
            var guidance = em.GetComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab);
            Assert.That(guidance.Beacon, Is.EqualTo(scene.First));
            Assert.That(guidance.State, Is.EqualTo(CogscarabGuidanceState.Tracking));
            Assert.That(em.GetComponent<ActionComponent>(scarab.RechargeGuidanceAction.Value).Toggled, Is.True);
        });
        await pair.RunSeconds(31);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab), Is.True));
        await ClockworkTestSetup.AssertPost(server,
            () => server.System<CogscarabSystem>().TryToggleRechargeGuidance((scene.Scarab, null)), Is.True);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab), Is.False);
            var action = em.GetComponent<CogscarabComponent>(scene.Scarab).RechargeGuidanceAction!.Value;
            Assert.That(em.GetComponent<ActionComponent>(action).Toggled, Is.False);
        });
        await ClockworkTestSetup.AssertPost(server,
            () => server.System<CogscarabSystem>().TryToggleRechargeGuidance((scene.Scarab, null)), Is.True);
        await ClockworkTestSetup.AssertPost(server,
            () => server.System<CogscarabSystem>().TryStartRechargeGuidance((scene.Scarab, null), automatic: true), Is.True);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab), Is.True));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LowWindUpActivatesOnceAndRearmsAfterRecharge()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(em, map.Grid));
        await server.WaitPost(() =>
        {
            var scarab = em.GetComponent<CogscarabComponent>(scene.Scarab);
            scarab.WindUpSeconds = 76;
            scarab.NextTick = server.ResolveDependency<IGameTiming>().CurTime;
        });
        await pair.RunSeconds(1.1f);
        await server.WaitAssertion(() => Assert.That(em.GetComponent<CogscarabComponent>(scene.Scarab).LowWindUpWarned, Is.True));
        await ClockworkTestSetup.AssertPost(server,
            () => server.System<CogscarabSystem>().TryToggleRechargeGuidance((scene.Scarab, null)), Is.True);
        await pair.RunSeconds(2);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab), Is.False));
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(scene.Scarab,
            em.GetComponent<TransformComponent>(scene.First).Coordinates));
        await pair.RunSeconds(5);
        await server.WaitAssertion(() => Assert.That(em.GetComponent<CogscarabComponent>(scene.Scarab).LowWindUpWarned, Is.False));
        await server.WaitPost(() =>
        {
            var scarab = em.GetComponent<CogscarabComponent>(scene.Scarab);
            scarab.WindUpSeconds = 76;
            scarab.NextTick = server.ResolveDependency<IGameTiming>().CurTime;
            server.System<SharedTransformSystem>().SetCoordinates(scene.Scarab, scene.Origin);
        });
        await pair.RunSeconds(1.1f);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab), Is.True));
        await pair.CleanReturnAsync();
    }

    [TestCase("deleted")]
    [TestCase("unanchored")]
    [TestCase("disguised")]
    public async Task LostBeaconIsReplacedAndArrivalMatchesActualRecharge(string loss)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(em, map.Grid));
        await ClockworkTestSetup.AssertPost(server,
            () => server.System<CogscarabSystem>().TryStartRechargeGuidance((scene.Scarab, null)), Is.True);
        await server.WaitPost(() =>
        {
            switch (loss)
            {
                case "deleted":
                    em.DeleteEntity(scene.First);
                    break;
                case "unanchored":
                    server.System<SharedTransformSystem>().Unanchor(scene.First, em.GetComponent<TransformComponent>(scene.First));
                    break;
                case "disguised":
                    var disguisable = em.EnsureComponent<DisguisableComponent>(scene.First);
                    disguisable.DisguisePrototypes.Add("TableBrass");
                    server.System<DisguiseSystem>().TryDisguise((scene.First, disguisable), "TableBrass");
                    break;
            }
        });
        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab).Beacon, Is.EqualTo(scene.Second));
        });
        await server.WaitPost(() =>
        {
            var scarab = em.GetComponent<CogscarabComponent>(scene.Scarab);
            scarab.BeaconRange = 2;
            scarab.WindUpSeconds = 100;
            server.System<SharedTransformSystem>().SetCoordinates(scene.Scarab,
                em.GetComponent<TransformComponent>(scene.Second).Coordinates.Offset(new Vector2(0, 1)));
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab).State,
                Is.EqualTo(CogscarabGuidanceState.InsideZone));
            Assert.That(em.GetComponent<CogscarabComponent>(scene.Scarab).WindUpSeconds, Is.GreaterThan(100));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SearchIgnoresOtherMapsAndFindsNewBeaconWhileEnabled()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var otherMap = await pair.CreateTestMap();
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(em, map.Grid));
        await server.WaitPost(() =>
        {
            Prepare(em, otherMap.Grid);
            em.DeleteEntity(scene.First);
            server.System<SharedTransformSystem>().Unanchor(scene.Second, em.GetComponent<TransformComponent>(scene.Second));
        });
        await ClockworkTestSetup.AssertPost(server,
            () => server.System<CogscarabSystem>().TryStartRechargeGuidance((scene.Scarab, null)), Is.True);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab).Beacon, Is.Null);
            Assert.That(em.GetComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab).State,
                Is.EqualTo(CogscarabGuidanceState.Unavailable));
        });
        await server.WaitPost(() => server.System<SharedTransformSystem>().AnchorEntity(
            (scene.Second, em.GetComponent<TransformComponent>(scene.Second))));
        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() =>
        {
            var guidance = em.GetComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab);
            Assert.That(guidance.Beacon, Is.EqualTo(scene.Second));
        });
        await server.WaitPost(() => em.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RechargeGuidanceIsPrivateToItsOwner()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(em, map.Grid));
        NetEntity owner = default;
        NetEntity witness = default;
        await server.WaitPost(() =>
        {
            server.PlayerMan.SetAttachedEntity(pair.Player!, scene.Scarab);
            owner = em.GetNetEntity(scene.Scarab);
            var other = em.SpawnEntity("SunriseMobCogscarab", scene.Origin.Offset(new Vector2(1, 0)));
            witness = em.GetNetEntity(other);
            server.System<CogscarabSystem>().TryStartRechargeGuidance((scene.Scarab, null));
            server.System<CogscarabSystem>().TryStartRechargeGuidance((other, null));
        });
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<CogscarabRechargeGuidanceComponent>(em.GetEntity(witness)), Is.True));
        await pair.Client.WaitAssertion(() =>
        {
            var clientEm = pair.Client.EntMan;
            Assert.That(clientEm.GetComponent<CogscarabRechargeGuidanceComponent>(clientEm.GetEntity(owner)).State,
                Is.EqualTo(CogscarabGuidanceState.Tracking));
            Assert.That(clientEm.HasComponent<CogscarabRechargeGuidanceComponent>(clientEm.GetEntity(witness)), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LowWindUpStartsSearchEvenWhenNoBeaconExists()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(em, map.Grid));
        await server.WaitPost(() =>
        {
            em.DeleteEntity(scene.First);
            em.DeleteEntity(scene.Second);
            var scarab = em.GetComponent<CogscarabComponent>(scene.Scarab);
            scarab.WindUpSeconds = 76;
            scarab.NextTick = server.ResolveDependency<IGameTiming>().CurTime;
        });
        await pair.RunSeconds(1.1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<CogscarabComponent>(scene.Scarab).LowWindUpWarned, Is.True);
            var guidance = em.GetComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab);
            Assert.That(guidance.Beacon, Is.Null);
            Assert.That(guidance.State, Is.EqualTo(CogscarabGuidanceState.Unavailable));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WrenchCannotRechargeCogscarabWithoutBeacon()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var coords = (await pair.CreateTestMap()).GridCoords;
        var scarab = await ClockworkTestSetup.Post(server, () => em.SpawnEntity("SunriseMobCogscarab", coords));
        const float initialCharge = 100f;

        await server.WaitAssertion(() =>
        {
            var cultist = em.SpawnEntity("MobHuman", coords);
            Assert.That(server.System<ClockworkCultistSystem>().TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            var wrench = em.SpawnEntity("Wrench", coords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(cultist, wrench), Is.True);

            em.GetComponent<CogscarabComponent>(scarab).WindUpSeconds = initialCharge;
            server.System<SharedInteractionSystem>().InteractUsing(cultist, wrench, scarab, coords, checkCanInteract: false);
        });

        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
            Assert.That(em.GetComponent<CogscarabComponent>(scarab).WindUpSeconds, Is.LessThan(initialCharge)));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SearchSwitchesToNearestBeaconAsScarabMoves()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var scene = await ClockworkTestSetup.Post(server, () => Prepare(em, map.Grid));
        await server.WaitPost(() =>
        {
            server.System<CogscarabSystem>().TryStartRechargeGuidance((scene.Scarab, null));
            server.System<SharedTransformSystem>().SetCoordinates(scene.Scarab,
                new EntityCoordinates(map.Grid, 34.5f, 0.5f));
        });
        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() =>
        {
            var guidance = em.GetComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab);
            Assert.That(guidance.Beacon, Is.EqualTo(scene.Second));
            Assert.That(guidance.State, Is.EqualTo(CogscarabGuidanceState.Tracking));
        });
        await server.WaitPost(() => em.GetComponent<CogscarabComponent>(scene.Scarab).BeaconRange = 20);
        await pair.RunSeconds(0.3f);
        await server.WaitAssertion(() =>
        {
            var guidance = em.GetComponent<CogscarabRechargeGuidanceComponent>(scene.Scarab);
            Assert.That(guidance.Beacon, Is.EqualTo(scene.Second));
            Assert.That(guidance.State, Is.EqualTo(CogscarabGuidanceState.InsideZone));
        });
        await pair.CleanReturnAsync();
    }

    private static Scene Prepare(IEntityManager em, Entity<MapGridComponent> grid)
    {
        var maps = em.System<SharedMapSystem>();
        var tiles = IoCManager.Resolve<ITileDefinitionManager>();
        for (var x = 0; x <= 45; x++)
        for (var y = -1; y <= 1; y++)
            maps.SetTile(grid, new Vector2i(x, y), new Tile(tiles["Plating"].TileId));
        ClockworkWave4AMechanicsTest.AddStationArea(em, grid);
        var firstCoords = new EntityCoordinates(grid, 20.5f, 0.5f);
        var secondCoords = new EntityCoordinates(grid, 40.5f, 0.5f);
        var firstPoint = em.SpawnEntity(null, firstCoords);
        em.AddComponent<WarpPointComponent>(firstPoint).Location = "Первый зарядный отсек";
        var secondPoint = em.SpawnEntity(null, secondCoords);
        em.AddComponent<WarpPointComponent>(secondPoint).Location = "Второй зарядный отсек";
        var first = em.SpawnEntity("SunriseHeraldsBeacon", firstCoords);
        var second = em.SpawnEntity("SunriseHeraldsBeacon", secondCoords);
        var origin = new EntityCoordinates(grid, 0.5f, 0.5f);
        var scarab = em.SpawnEntity("SunriseMobCogscarab", origin);
        return new Scene(scarab, first, second, origin);
    }

    private sealed record Scene(EntityUid Scarab, EntityUid First, EntityUid Second, EntityCoordinates Origin);
}
