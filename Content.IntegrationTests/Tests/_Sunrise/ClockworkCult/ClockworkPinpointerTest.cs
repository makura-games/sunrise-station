using System.Numerics;
using System.Linq;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Pinpointer;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkPinpointerTest
{
    [Test]
    public async Task SealPopupIncludesRoundedDistanceAndOmitsItWithoutSignal()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var other = await pair.CreateTestMap();
        EntityUid user = default, pointer = default, seal = default, ruleUid = default;
        var originalBody = await ClockworkTestSetup.Post(server, () => pair.Player!.AttachedEntity);
        try
        {
            await server.WaitPost(() =>
            {
                ruleUid = server.System<GameTicker>().AddGameRule((EntProtoId) "ClockworkCult");
                server.System<GameTicker>().StartGameRule(ruleUid);
                var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
                rule.Stage = ClockworkCultStage.BreakSeals;
                user = em.SpawnEntity("MobHuman", map.GridCoords);
                server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false, rule: rule);
                server.PlayerMan.SetAttachedEntity(pair.Player!, user);
                pointer = em.SpawnEntity("SunriseClockworkPinpointer", map.GridCoords);
                seal = em.SpawnEntity("SunriseClockworkSealDial", map.GridCoords.Offset(new Vector2(12.6f, 0)));
            });
            await pair.RunTicksSync(10);
            await server.WaitPost(() =>
                em.EventBus.RaiseLocalEvent(pointer, new ActivateInWorldEvent(user, pointer, true)));
            await pair.RunTicksSync(10);
            var expected = await ClockworkTestSetup.Post(server, () =>
                server.ResolveDependency<ILocalizationManager>().DefaultCulture?.TwoLetterISOLanguageName == "ru"
                    ? "Компас настроен на: небесная печать циферблата. Расстояние: 13 м."
                    : "Compass locked onto: celestial clock dial seal. Distance: 13 m.");
            await client.WaitAssertion(() => Assert.That(
                client.System<Content.Client.Popups.PopupSystem>().WorldLabels.Select(label => label.Text),
                Does.Contain(expected)));
            await server.WaitPost(() =>
            {
                server.System<SharedTransformSystem>().SetCoordinates(seal, other.GridCoords);
                em.EventBus.RaiseLocalEvent(pointer, new ActivateInWorldEvent(user, pointer, true));
            });
            await pair.RunTicksSync(10);
            var unavailable = await ClockworkTestSetup.Post(server, () => Loc.GetString("clockwork-pinpointer-no-targets"));
            await client.WaitAssertion(() => Assert.That(
                client.System<Content.Client.Popups.PopupSystem>().WorldLabels.Select(label => label.Text),
                Does.Contain(unavailable)));
            await server.WaitAssertion(() => Assert.That(em.GetComponent<PinpointerComponent>(pointer).IsActive, Is.False));
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.PlayerMan.SetAttachedEntity(pair.Player!, originalBody);
                server.System<GameTicker>().EndGameRule(ruleUid);
                em.DeleteEntity(ruleUid);
                em.DeleteEntity(other.MapUid);
            });
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RitualZonesCycleOnSameMapAndSwitchToSeals()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var other = await pair.CreateTestMap();
        EntityUid ruleUid = default, user = default, pointer = default, dial = default;
        ClockworkCultRuleComponent rule = default!;
        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var tiles = server.ResolveDependency<ITileDefinitionManager>();
            ClockworkTestSetup.EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 2);
            ClockworkTestSetup.EnsureFloor(maps, tiles, map.Grid, map.GridCoords.Offset(new Vector2(30, 0)), 2);
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule((EntProtoId) "ClockworkCult");
            ticker.StartGameRule(ruleUid);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            rule.Stage = ClockworkCultStage.NeedHeart;
            rule.RitualZones.Clear();
            rule.RitualZones.Add(("Рядом", map.GridCoords));
            rule.RitualZones.Add(("Другая карта", other.GridCoords));
            rule.RitualZones.Add(("Восток", map.GridCoords.Offset(new Vector2(30, 0))));
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false, rule: rule);
            pointer = em.SpawnEntity("SunriseClockworkPinpointer", map.GridCoords);
        });
        async Task Activate()
        {
            await server.WaitPost(() =>
            {
                var ev = new ActivateInWorldEvent(user, pointer, true);
                em.EventBus.RaiseLocalEvent(pointer, ev);
            });
            await pair.RunTicksSync(2);
        }
        await Activate();
        await server.WaitAssertion(() =>
        {
            var pin = em.GetComponent<PinpointerComponent>(pointer);
            Assert.That(pin.IsActive, Is.True);
            Assert.That(pin.TargetName, Is.EqualTo("Рядом"));
            Assert.That(pin.DistanceToTarget, Is.EqualTo(Distance.Reached));
        });
        await Activate();
        await server.WaitAssertion(() =>
        {
            var pin = em.GetComponent<PinpointerComponent>(pointer);
            Assert.That(pin.TargetName, Is.EqualTo("Восток"));
            Assert.That(pin.DistanceToTarget, Is.EqualTo(Distance.Far));
            var angle = pin.ArrowAngle;
            Assert.That(angle.EqualsApprox(Angle.FromDegrees(90)), Is.True, $"East arrow: {angle}");
        });
        await Activate();
        await server.WaitAssertion(() => Assert.That(
            em.GetComponent<PinpointerComponent>(pointer).TargetName, Is.EqualTo("Рядом")));
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(pointer, other.GridCoords));
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            var pin = em.GetComponent<PinpointerComponent>(pointer);
            Assert.That(pin.IsActive, Is.False);
            Assert.That(pin.TargetName, Is.Null);
        });
        await server.WaitPost(() =>
        {
            server.System<SharedTransformSystem>().SetCoordinates(pointer, map.GridCoords);
            rule.Stage = ClockworkCultStage.BreakSeals;
            dial = em.SpawnEntity("SunriseClockworkSealDial", map.GridCoords.Offset(new Vector2(1, 0)));
        });
        await Activate();
        await server.WaitAssertion(() =>
        {
            var pin = em.GetComponent<PinpointerComponent>(pointer);
            Assert.That(pin.Target, Is.EqualTo(dial));
            Assert.That(em.GetComponent<ClockworkPinpointerComponent>(pointer).TargetMode,
                Is.EqualTo(ClockworkPartType.Dial));
        });
        await server.WaitPost(() => rule.Stage = ClockworkCultStage.DemandsPower);
        await pair.RunSeconds(3);
        await server.WaitAssertion(() => Assert.That(
            em.GetComponent<PinpointerComponent>(pointer).IsActive, Is.False));
        await Activate();
        await server.WaitAssertion(() =>
        {
            var pin = em.GetComponent<PinpointerComponent>(pointer);
            Assert.That(pin.IsActive, Is.False);
            Assert.That(pin.Target, Is.Null);
        });
        await server.WaitPost(() =>
        {
            server.System<GameTicker>().EndGameRule(ruleUid);
            em.DeleteEntity(ruleUid);
            em.DeleteEntity(other.MapUid);
        });
        await pair.CleanReturnAsync();
    }
}
