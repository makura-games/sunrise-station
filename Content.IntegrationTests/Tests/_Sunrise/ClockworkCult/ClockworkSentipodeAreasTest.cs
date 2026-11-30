using System.Linq;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared.Station.Components;
using Content.Shared.Warps;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkSentipodeAreasTest
{
    [Test]
    public async Task SentipodeAreasAreAvailableBeforeMapInit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Destructive = true });
        var server = pair.Server;
        var em = server.EntMan;
        EntityUid mapUid = default, gridUid = default, ruleUid = default;
        var loaded = false;
        var allPoints = 0;
        var activePoints = 0;
        var namedPoints = 0;
        var initializedAreas = 0;
        await server.WaitPost(() =>
        {
            loaded = server.System<MapLoaderSystem>().TryLoadMap(new ResPath("/Maps/_Sunrise/Station/train.yml"),
                out var map, out var grids);
            if (!loaded)
                return;
            mapUid = map!.Value.Owner;
            var maps = server.System<SharedMapSystem>();
            gridUid = grids!.MaxBy(g => maps.GetFilledTileCount(g)).Owner;
            var station = em.SpawnEntity(null, MapCoordinates.Nullspace);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, gridUid);
            var points = em.AllEntityQueryEnumerator<WarpPointComponent, TransformComponent>();
            while (points.MoveNext(out _, out var point, out var xform))
            {
                if (xform.GridUid != gridUid || point.Follow)
                    continue;
                allPoints++;
                if (point.Location != null)
                    namedPoints++;
            }
            var active = em.EntityQueryEnumerator<WarpPointComponent, TransformComponent>();
            while (active.MoveNext(out _, out _, out var xform))
            {
                if (xform.GridUid == gridUid)
                    activePoints++;
            }
        });
        TestContext.Out.WriteLine($"Sentipode before MapInit: all={allPoints}, named={namedPoints}, active={activePoints}");
        await server.WaitAssertion(() =>
        {
            Assert.That(loaded, Is.True);
            Assert.That(allPoints, Is.EqualTo(79));
            Assert.That(namedPoints, Is.EqualTo(18));
            Assert.That(activePoints, Is.Zero);
            Assert.That(server.System<ClockworkConstructionPolicySystem>().GetAreaSnapshot(gridUid),
                Has.Count.EqualTo(namedPoints));
        });
        await server.WaitPost(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule((Robust.Shared.Prototypes.EntProtoId) "ClockworkCult");
            ticker.StartGameRule(ruleUid);
        });
        await server.WaitAssertion(() =>
        {
            var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            var areas = server.System<ClockworkConstructionPolicySystem>().GetAreaSnapshot(gridUid);
            Assert.That(rule.RitualZones, Has.Count.EqualTo(3));
            Assert.That(rule.RitualZones.All(z => areas.Any(a =>
                Robust.Shared.Localization.Loc.GetString(a.Name) == z.Name)), Is.True);
        });
        await server.WaitPost(() =>
        {
            server.System<SharedMapSystem>().InitializeMap(em.GetComponent<MapComponent>(mapUid).MapId);
            var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            rule.Stage = ClockworkCultStage.NeedHeart;
            server.System<ClockworkCultRuleSystem>().RefreshRitualZones(rule);
        });
        await server.WaitAssertion(() =>
        {
            var areas = server.System<ClockworkConstructionPolicySystem>().GetAreaSnapshot(gridUid);
            initializedAreas = areas.Count;
            Assert.That(areas.Count, Is.GreaterThan(namedPoints));
            var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            Assert.That(rule.RitualZones.All(z => areas.Any(a =>
                Robust.Shared.Localization.Loc.GetString(a.Name) == z.Name)), Is.True);
        });
        TestContext.Out.WriteLine($"Sentipode after MapInit: snapshot={initializedAreas}");
        await server.WaitPost(() =>
        {
            server.System<GameTicker>().EndGameRule(ruleUid);
            em.DeleteEntity(ruleUid);
            em.DeleteEntity(mapUid);
        });
        await pair.CleanReturnAsync();
    }
}
