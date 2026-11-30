using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.Atmos.Components;
using Content.Server.GameTicking;
using Content.Server.Physics.Components;
using Content.Server.RoundEnd;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Server.Chat;
using Content.Shared.AlertLevel;
using Content.Shared.Bible.Components;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mindshield.Components;
using Content.Shared.Parallax;
using Content.Shared.Stunnable;
using Content.Shared.Wall;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkArkAndAscensionTest
{
    private static readonly EntProtoId ClockworkGameRuleProtoId = "ClockworkCult";
    private static readonly EntProtoId AltarProtoId = "SunriseAltarCredence";
    private static readonly EntProtoId HeartProtoId = "SunriseHeartOfRatvar";
    private static readonly EntProtoId ShardProtoId = "SunriseStrangeShard";

    [TestPrototypes]
    private const string AlternatePrototypes = """
- type: worldConversionMap
  id: SunriseTestArkConversion
  defaultFloorTile: FloorWood

- type: entity
  id: SunriseTestArkMarkedWall
  parent: WallSolid
  components:
  - type: ClockworkCultWall

- type: entity
  id: SunriseTestArkProtectedWall
  parent: WallPlastitaniumIndestructible
""";

    [Test]
    public async Task ArkUsesConfiguredConversionMapAndPreservesMarkedWalls()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        EntityUid ark = default;
        EntityUid marked = default;
        EntityUid protectedWall = default;
        EntityUid ordinary = default;
        EntityUid rule = default;

        await server.WaitPost(() =>
        {
            ClockworkTestSetup.EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 4, floorId: "FloorSteel");
            var ticker = server.System<GameTicker>();
            rule = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(rule);
            var cultRule = em.GetComponent<ClockworkCultRuleComponent>(rule);
            cultRule.Stage = ClockworkCultStage.NeedsSummoning;
            marked = em.SpawnEntity("SunriseTestArkMarkedWall", map.GridCoords.Offset(new Vector2(1, 0)));
            protectedWall = em.SpawnEntity("SunriseTestArkProtectedWall", map.GridCoords.Offset(new Vector2(-1, 0)));
            ordinary = em.SpawnEntity("WallSolid", map.GridCoords.Offset(new Vector2(0, 1)));
            var heart = em.SpawnEntity(HeartProtoId, map.GridCoords);
            server.System<HeartOfRatvarSystem>().TransformHeartToArk(
                (heart, em.GetComponent<HeartOfRatvarComponent>(heart), em.GetComponent<TransformComponent>(heart)));
            ark = cultRule.ActiveArk!.Value;
            var component = em.GetComponent<ArkOfClockworkJusticarComponent>(ark);
            component.ConversionMap = "SunriseTestArkConversion";
            component.PulseRange = 3f;
            component.NextPulse = timing.CurTime;
        });
        await pair.RunSeconds(1.2f);
        await WaitForConversion(pair, server.System<WorldConversionSystem>());
        await server.WaitAssertion(() =>
        {
            var tile = maps.GetTileRef(map.Grid, maps.CoordinatesToTile(map.Grid, map.Grid.Comp, map.GridCoords));
            Assert.That(((ContentTileDefinition) tiles[tile.Tile.TypeId]).ID, Is.EqualTo("FloorWood"));
            Assert.That(em.EntityExists(ordinary), Is.False);
            Assert.That(em.EntityExists(marked) && em.HasComponent<ClockworkCultWallComponent>(marked), Is.True);
            Assert.That(em.EntityExists(protectedWall) && em.HasComponent<WallComponent>(protectedWall), Is.True);
        });
        await server.WaitPost(() =>
        {
            em.DeleteEntity(ark);
            em.DeleteEntity(rule);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ArkDisruptionQueuesConfiguredExplosion()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var ark = em.SpawnEntity("SunriseArkOfClockworkJusticar", map.GridCoords);
            var component = em.GetComponent<ArkOfClockworkJusticarComponent>(ark);
            component.Disrupting = true;
            component.DisruptionExplosionTime = server.ResolveDependency<IGameTiming>().CurTime;
            component.DisruptionExplosionIntensity = 100f;
            component.DisruptionExplosionSlope = 2f;
            component.DisruptionExplosionMaxTileIntensity = 7f;
            server.System<HeartOfRatvarSystem>().Update(0f);

            // Очередь проверяется до тика взрывов: это фактический запрос потребителю, а не копия полей Ковчега.
            var explosions = server.System<Content.Server.Explosion.EntitySystems.ExplosionSystem>();
            var queue = (System.Collections.Generic.Queue<Content.Server.Explosion.EntitySystems.QueuedExplosion>)
                typeof(Content.Server.Explosion.EntitySystems.ExplosionSystem)
                    .GetField("_explosionQueue", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(explosions)!;
            Assert.That(queue.Count, Is.EqualTo(1));
            var explosion = queue.Peek();
            Assert.That(explosion.Cause, Is.EqualTo(ark));
            Assert.That(explosion.TotalIntensity, Is.EqualTo(100f));
            Assert.That(explosion.Slope, Is.EqualTo(2f));
            Assert.That(explosion.MaxTileIntensity, Is.EqualTo(7f));
            Assert.That(explosion.Proto.ID, Is.EqualTo("Default"));
        });
        await pair.RunTicksSync(10);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AvertedApocalypseUsesConfiguredRoundEndDelay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var timing = server.ResolveDependency<IGameTiming>();
        var roundEnd = server.System<RoundEndSystem>();
        ClockworkCultRuleComponent rule = default!;
        await server.WaitPost(() =>
        {
            var uid = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(uid);
            rule = em.GetComponent<ClockworkCultRuleComponent>(uid);
            rule.PostAwakeningRoundEndDelay = TimeSpan.FromSeconds(5);
            rule.Stage = ClockworkCultStage.HasRisen;
            rule.ApocalypseActive = true;
            rule.ApocalypseStage = ClockworkApocalypseStage.Delta;
            rule.ApocalypseClimaxDelay = 0;
            rule.ApocalypseStartTime = timing.CurTime;
            rule.ActiveRatvar = null;
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ApocalypseOutcome, Is.EqualTo(ClockworkApocalypseOutcome.Averted));
            Assert.That(roundEnd.IsRoundEndRequested(), Is.True);
            Assert.That(roundEnd.ExpectedCountdownEnd - roundEnd.LastCountdownStart, Is.EqualTo(TimeSpan.FromSeconds(5)));
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        });
        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(timing.CurTime, Is.LessThan(roundEnd.ExpectedCountdownEnd));
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        });
        await pair.CleanReturnAsync();
    }

    private static async Task WaitForConversion(TestPair pair, WorldConversionSystem conversion)
    {
        for (var i = 0; i < 200; i++)
        {
            await pair.RunTicksSync(5);
            var pending = false;
            await pair.Server.WaitAssertion(() => pending = conversion.HasPendingConversions);
            if (!pending)
                return;
        }
        Assert.Fail("Конверсия не завершилась за отведённое число тиков.");
    }


    /// <summary>
    /// Тест 1: Разделение стадий NeedsSummoning и SummoningArk в StudyVeil,
    /// динамические переходы стадий Ковчега 1 -> 2 -> 3 пропорционально CountdownDuration и ExaminedEvent.
    /// </summary>
    [Test]
    public async Task ArkDynamicStagesAndExamineTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var ruleSys = server.System<ClockworkCultRuleSystem>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var examineSys = server.System<ExamineSystemShared>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();
        var timing = server.ResolveDependency<IGameTiming>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid ruleEnt = default;
        ClockworkCultRuleComponent rule = default!;
        EntityUid arkUid = default;
        EntityUid cultist = default;
        EntityUid crew = default;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, coords, 2);
            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            rule = entMan.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
            rule.Stage = ClockworkCultStage.NeedsSummoning;

            // До запуска Ковчега StudyVeil просит пронзить Сердце осколком.
            Assert.That(ruleSys.GetStudyVeilReport(rule), Is.EqualTo(Loc.GetString("clockwork-study-stage-4")));

            cultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(2, 0)));
            crew = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(-2, 0)));
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            var heartUid = entMan.SpawnEntity(HeartProtoId, coords);
            var heartComp = entMan.GetComponent<HeartOfRatvarComponent>(heartUid);
            heartSys.TransformHeartToArk((heartUid, heartComp, entMan.GetComponent<TransformComponent>(heartUid)));

            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.SummoningArk));
            Assert.That(rule.ActiveArk, Is.Not.Null);
            Assert.That(ruleSys.GetStudyVeilReport(rule), Is.EqualTo(Loc.GetString("clockwork-study-stage-ark")));

            arkUid = rule.ActiveArk!.Value;
            var arkComp = entMan.GetComponent<ArkOfClockworkJusticarComponent>(arkUid);

            // Задаём нестандартную длительность 3с, чтобы проверить динамические пороги (1/3 и 2/3, не 60/120с).
            arkComp.CountdownDuration = TimeSpan.FromSeconds(3);
            arkComp.CountdownEnd = timing.CurTime + arkComp.CountdownDuration;
            Assert.That(arkComp.ActivationStage, Is.EqualTo(ClockworkArkStage.Invocation));

            var cultText1 = FormattedMessage.RemoveMarkupOrThrow(examineSys.GetExamineText(arkUid, cultist).ToMarkup());
            var crewText1 = FormattedMessage.RemoveMarkupOrThrow(examineSys.GetExamineText(arkUid, crew).ToMarkup());
            Assert.That(cultText1, Does.Contain(FormattedMessage.RemoveMarkupOrThrow(Loc.GetString("clockwork-ark-examine-stage-1-cult"))));
            Assert.That(crewText1, Does.Contain(FormattedMessage.RemoveMarkupOrThrow(Loc.GetString("clockwork-ark-examine-stage-1-crew"))));
        });

        await pair.RunSeconds(1.2f);

        await server.WaitAssertion(() =>
        {
            var arkComp = entMan.GetComponent<ArkOfClockworkJusticarComponent>(arkUid);
            Assert.That(arkComp.ActivationStage, Is.EqualTo(ClockworkArkStage.Charging));

            var cultText2 = FormattedMessage.RemoveMarkupOrThrow(examineSys.GetExamineText(arkUid, cultist).ToMarkup());
            var crewText2 = FormattedMessage.RemoveMarkupOrThrow(examineSys.GetExamineText(arkUid, crew).ToMarkup());
            Assert.That(cultText2, Does.Contain(FormattedMessage.RemoveMarkupOrThrow(Loc.GetString("clockwork-ark-examine-stage-2-cult"))));
            Assert.That(crewText2, Does.Contain(FormattedMessage.RemoveMarkupOrThrow(Loc.GetString("clockwork-ark-examine-stage-2-crew"))));
        });

        await pair.RunSeconds(1.0f);

        await server.WaitAssertion(() =>
        {
            var arkComp = entMan.GetComponent<ArkOfClockworkJusticarComponent>(arkUid);
            Assert.That(arkComp.ActivationStage, Is.EqualTo(ClockworkArkStage.Opening));

            var cultText3 = FormattedMessage.RemoveMarkupOrThrow(examineSys.GetExamineText(arkUid, cultist).ToMarkup());
            var crewText3 = FormattedMessage.RemoveMarkupOrThrow(examineSys.GetExamineText(arkUid, crew).ToMarkup());
            Assert.That(cultText3, Does.Contain(FormattedMessage.RemoveMarkupOrThrow(Loc.GetString("clockwork-ark-examine-stage-3-cult"))));
            Assert.That(crewText3, Does.Contain(FormattedMessage.RemoveMarkupOrThrow(Loc.GetString("clockwork-ark-examine-stage-3-crew"))));

            entMan.DeleteEntity(arkUid);
            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 2: Активный тик Ковчега разбирает обычные стены в радиусе 2 тайлов,
    /// не трогает стены дальше 2 тайлов и неразрушимые стены, и даёт +10 энергии культа.
    /// </summary>
    [Test]
    public async Task ArkWallDismantleAndPowerGenerationTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid ruleEnt = default;
        ClockworkCultRuleComponent rule = default!;
        EntityUid arkUid = default;
        EntityUid nearWall = default;
        EntityUid exteriorWall = default;
        EntityUid farWall = default;
        EntityUid indestructibleWall = default;
        int initialPower = 0;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, coords, 4);
            // Делаем тайл (0, 3) пустым космосом, чтобы стена на (0, 2) была внешней обшивкой.
            var centerTile = mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp, coords);
            mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, centerTile + new Vector2i(0, 3), Tile.Empty);

            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            rule = entMan.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
            rule.Stage = ClockworkCultStage.NeedsSummoning;
            rule.ClockworkPower = 100;
            initialPower = rule.ClockworkPower;

            nearWall = entMan.SpawnEntity("WallSolid", coords.Offset(new Vector2(2, 0)));
            exteriorWall = entMan.SpawnEntity("WallSolid", coords.Offset(new Vector2(0, 2)));
            farWall = entMan.SpawnEntity("WallSolid", coords.Offset(new Vector2(3, 0)));
            indestructibleWall = entMan.SpawnEntity("WallPlastitaniumIndestructible", coords.Offset(new Vector2(-1, 0)));

            var heartUid = entMan.SpawnEntity(HeartProtoId, coords);
            var heartComp = entMan.GetComponent<HeartOfRatvarComponent>(heartUid);
            heartSys.TransformHeartToArk((heartUid, heartComp, entMan.GetComponent<TransformComponent>(heartUid)));
            arkUid = rule.ActiveArk!.Value;
        });

        await pair.RunSeconds(1.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ClockworkPower, Is.GreaterThanOrEqualTo(initialPower + 10));

            // Обычная внутренняя стена в радиусе 2 тайлов разобрана (либо удалена, либо потеряла WallComponent при переходе в girder).
            var nearWallIntact = entMan.EntityExists(nearWall) && entMan.HasComponent<WallComponent>(nearWall);
            Assert.That(nearWallIntact, Is.False);

            // Внешняя стена обшивки на границе с космосом, стена на 3 тайлах и неразрушимая стена не тронуты.
            Assert.That(entMan.EntityExists(exteriorWall) && entMan.HasComponent<WallComponent>(exteriorWall) && entMan.HasComponent<AirtightComponent>(exteriorWall), Is.True);
            Assert.That(entMan.EntityExists(farWall) && entMan.HasComponent<WallComponent>(farWall), Is.True);
            Assert.That(entMan.EntityExists(indestructibleWall) && entMan.HasComponent<WallComponent>(indestructibleWall), Is.True);

            entMan.DeleteEntity(arkUid);
            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 3: Срыв Ковчега при разрушении — задержка 2.7с до взрыва, остановка AudioStream,
    /// откат стадии правила на NeedHeart с сохранением ритуальных зон и возможностью нового призыва Сердца.
    /// </summary>
    [Test]
    public async Task ArkDisruptionDelayAudioCleanupAndRollbackTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var damageSys = server.System<DamageableSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var examineSys = server.System<ExamineSystemShared>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();
        var xformSys = server.System<SharedTransformSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var retryCoords = coords.Offset(new Vector2(6, 0));

        EntityUid ruleEnt = default;
        ClockworkCultRuleComponent rule = default!;
        EntityUid arkUid = default;
        EntityUid cultist = default;
        TimeSpan firstExplosionTime = default;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, coords, 8);

            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            rule = entMan.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
            rule.Stage = ClockworkCultStage.NeedsSummoning;
            rule.RitualZones.Clear();
            rule.RitualZones.Add(("TestZone", retryCoords));

            cultist = entMan.SpawnEntity("MobHuman", retryCoords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            var heartUid = entMan.SpawnEntity(HeartProtoId, coords);
            var heartComp = entMan.GetComponent<HeartOfRatvarComponent>(heartUid);
            heartSys.TransformHeartToArk((heartUid, heartComp, entMan.GetComponent<TransformComponent>(heartUid)));
            arkUid = rule.ActiveArk!.Value;

            var arkComp = entMan.GetComponent<ArkOfClockworkJusticarComponent>(arkUid);
            arkComp.StageAudioStream = entMan.SpawnEntity(null, coords);
            arkComp.PulseAudioStream = entMan.SpawnEntity(null, coords);

            var fatalDamage = new DamageSpecifier();
            fatalDamage.DamageDict["Blunt"] = 5000;
            damageSys.TryChangeDamage(arkUid, fatalDamage, ignoreResistances: true);

            // Сразу после фатального урона Ковчег входит в срыв на 2.7с, а потоки очищены.
            Assert.That(entMan.EntityExists(arkUid), Is.True);
            Assert.That(arkComp.Disrupting, Is.True);
            Assert.That(arkComp.StageAudioStream, Is.Null);
            Assert.That(arkComp.PulseAudioStream, Is.Null);
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.SummoningArk));
            firstExplosionTime = arkComp.DisruptionExplosionTime;

            // Повторный урон во время срыва блокируется и не сдвигает таймер.
            damageSys.TryChangeDamage(arkUid, fatalDamage, ignoreResistances: true);
            Assert.That(arkComp.DisruptionExplosionTime, Is.EqualTo(firstExplosionTime));
        });

        // Спустя 1.0с Ковчег всё ещё существует и находится в состоянии срыва.
        await pair.RunSeconds(1.0f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(arkUid), Is.True);
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.SummoningArk));
            var crew = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0, 4)));
            var examineText = FormattedMessage.RemoveMarkupOrThrow(examineSys.GetExamineText(arkUid, crew).ToMarkup());
            Assert.That(examineText, Does.Contain(FormattedMessage.RemoveMarkupOrThrow(Loc.GetString("clockwork-ark-examine-disrupting-crew"))));
        });

        // После истечения 2.7с Ковчег взрывается и откатывает правило в NeedHeart с сохранением зон.
        await pair.RunSeconds(2.0f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(arkUid), Is.False);
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedHeart));
            Assert.That(rule.ActiveArk, Is.Null);
            Assert.That(rule.RitualZones.Count, Is.EqualTo(1));

            // Культист может заново призвать Сердце на Алтаре в сохранённой ритуальной зоне.
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, retryCoords, 1);
            xformSys.SetCoordinates(cultist, retryCoords);
            var newAltar = entMan.SpawnEntity(AltarProtoId, retryCoords);
            var altarXform = entMan.GetComponent<TransformComponent>(newAltar);
            if (!altarXform.Anchored)
                xformSys.AnchorEntity((newAltar, altarXform));
            var newShard = entMan.SpawnEntity(ShardProtoId, retryCoords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, newShard), Is.True);
            Assert.That(heartSys.TryCompleteSummonHeartWithShard(newAltar, newShard, cultist), Is.True);
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.BreakSeals));
            Assert.That(rule.ActiveHeart, Is.Not.Null);

            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 4: Завершение отсчёта Ковчега -> 12.5с неуязвимая фаза прорыва -> спавн SunriseRatvarJusticiar
    /// (без ванильного MobRatvarSpawn и AnnounceOnSpawn), пошаговая фаза apocalypse (объявление, код Дельта,
    /// финальная кульминация) и завершение раунда с дефолтным серверным таймером CCVars.RoundRestartTime.
    /// </summary>
    [Test]
    public async Task ArkBreachAndSunriseRatvarAwakeningTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var damageSys = server.System<DamageableSystem>();
        var examineSys = server.System<ExamineSystemShared>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var config = server.ResolveDependency<IConfigurationManager>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid ruleEnt = default;
        ClockworkCultRuleComponent rule = default!;
        EntityUid arkUid = default;
        EntityUid cultist = default;
        EntityUid stationUid = default;
        EntityUid ratvarUid = default;

        var originalLobbyEnabled = false;
        var originalRestartTime = 0f;
        await server.WaitPost(() =>
        {
            originalLobbyEnabled = config.GetCVar(CCVars.GameLobbyEnabled);
            originalRestartTime = config.GetCVar(CCVars.RoundRestartTime);
        });

        try
        {
            await server.WaitPost(() =>
            {
                config.SetCVar(CCVars.GameLobbyEnabled, true);
                config.SetCVar(CCVars.RoundRestartTime, 0.5f);
                ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, coords, 3, floorId: "FloorSteel");
            });
            // Создаём станцию с AlertLevelComponent для проверки перехода на код Дельта.
            await server.WaitPost(() =>
            {
                stationUid = entMan.SpawnEntity("DevStation", MapCoordinates.Nullspace);
                ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
                ticker.StartGameRule(ruleEnt);
                rule = entMan.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
                rule.Stage = ClockworkCultStage.NeedsSummoning;
                rule.ApocalypseStage1Delay = 0.35f;
                rule.ApocalypseDeltaDelay = 0.65f;
                rule.ApocalypseClimaxDelay = 0.95f;
                rule.ApocalypseClimaxDuration = 1.0f;
                rule.ApocalypseClimaxWaveOffset = 0.15f;
                rule.ApocalypseClimaxFlashOffset = 0.6f;
                cultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(2, 0)));
            });
            await ClockworkTestSetup.AssertPost(server, () => cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);
            var heartUid = await ClockworkTestSetup.Post(server, () => entMan.SpawnEntity(HeartProtoId, coords));
            var heartComp = await ClockworkTestSetup.Post(server, () => entMan.GetComponent<HeartOfRatvarComponent>(heartUid));
            await server.WaitPost(() =>
            {
                heartSys.TransformHeartToArk((heartUid, heartComp, entMan.GetComponent<TransformComponent>(heartUid)));
                arkUid = rule.ActiveArk!.Value;
            });
            var initialArkComp = await ClockworkTestSetup.Post(server, () => entMan.GetComponent<ArkOfClockworkJusticarComponent>(arkUid));
            await server.WaitPost(() =>
            {
                initialArkComp.CountdownDuration = TimeSpan.FromSeconds(0.6);
                initialArkComp.CountdownEnd = timing.CurTime + initialArkComp.CountdownDuration;
                initialArkComp.BreachDuration = TimeSpan.FromSeconds(0.8);
                initialArkComp.SpawnEffectLeadTime = TimeSpan.FromSeconds(0.7);
                initialArkComp.StageAudioStream = entMan.SpawnEntity(null, coords);
                initialArkComp.PulseAudioStream = entMan.SpawnEntity(null, coords);
            });

            // После окончания обратного отсчёта Ковчег входит в фазу прорыва и становится неуязвимым.
            await pair.RunSeconds(0.8f);

            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.EntityExists(arkUid), Is.True);
                var arkComp = entMan.GetComponent<ArkOfClockworkJusticarComponent>(arkUid);
                Assert.That(arkComp.Breaching, Is.True);
                Assert.That(arkComp.SpawnEffectSpawned, Is.True);
                Assert.That(arkComp.StageAudioStream, Is.Null);
                Assert.That(arkComp.PulseAudioStream, Is.Null);
                Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.SummoningArk));

                // Эффект появления Ратвара спавнится без AnnounceOnSpawn.
                var spawnEffectFound = false;
                var effectQuery = entMan.EntityQueryEnumerator<MetaDataComponent>();
                while (effectQuery.MoveNext(out var effectUid, out var effectMeta))
                {
                    if (effectMeta.EntityPrototype?.ID == "SunriseRatvarSpawnEffect")
                    {
                        spawnEffectFound = true;
                        Assert.That(entMan.HasComponent<AnnounceOnSpawnComponent>(effectUid), Is.False);
                    }
                }
                Assert.That(spawnEffectFound, Is.True);

                var examineText = FormattedMessage.RemoveMarkupOrThrow(examineSys.GetExamineText(arkUid, cultist).ToMarkup());
                Assert.That(examineText, Does.Contain(FormattedMessage.RemoveMarkupOrThrow(Loc.GetString("clockwork-ark-examine-breaching-cult"))));

            });

            // Урон во время прорыва игнорируется.
            await server.WaitPost(() =>
            {
                var fatalDamage = new DamageSpecifier { DamageDict = { ["Blunt"] = 5000 } };
                damageSys.TryChangeDamage(arkUid, fatalDamage, ignoreResistances: true);
            });
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.GetComponent<ArkOfClockworkJusticarComponent>(arkUid).Disrupting, Is.False);
                Assert.That(entMan.EntityExists(arkUid), Is.True);
            });

            // После завершения фазы прорыва появляется SunriseRatvarJusticiar, но раунд НЕ завершается мгновенно!
            await pair.RunSeconds(0.75f);

            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.EntityExists(arkUid), Is.False);
                Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.HasRisen));
                Assert.That(rule.HasRisen, Is.True);
                Assert.That(rule.ActiveArk, Is.Null);
                Assert.That(rule.ApocalypseActive, Is.True);
                Assert.That(rule.ApocalypseStage, Is.EqualTo(ClockworkApocalypseStage.Presence));
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));

                var ratvarQuery = entMan.EntityQueryEnumerator<RatvarJusticiarComponent, MetaDataComponent>();
                Assert.That(ratvarQuery.MoveNext(out ratvarUid, out _, out var ratvarMeta), Is.True);
                Assert.That(ratvarMeta.EntityPrototype?.ID, Is.EqualTo("SunriseRatvarJusticiar"));
                Assert.That(entMan.HasComponent<AnnounceOnSpawnComponent>(ratvarUid), Is.False);
                Assert.That(entMan.HasComponent<RandomWalkComponent>(ratvarUid), Is.False);
                Assert.That(entMan.TryGetComponent<Content.Shared.Warps.WarpPointComponent>(ratvarUid, out var ratvarWarp), Is.True);
                Assert.That(ratvarWarp!.Follow, Is.True);
                Assert.That(ratvarWarp.Location, Is.EqualTo("location-sunrise-ratvar"));
                Assert.That(entMan.TryGetComponent<PhysicsComponent>(ratvarUid, out var ratvarPhysics), Is.True);
                Assert.That(ratvarPhysics!.LinearVelocity.LengthSquared(), Is.GreaterThan(0.05f));
                Assert.That(ratvarPhysics.LinearVelocity.Length(), Is.LessThanOrEqualTo(0.6f));
                Assert.That(rule.ApocalypseAmbientStream, Is.Not.Null);

                // Параллакс карты переключился на ClockworkRatvar.
                Assert.That(entMan.TryGetComponent<ParallaxComponent>(map.MapUid, out var parallax), Is.True);
                Assert.That(parallax!.Parallax, Is.EqualTo("ClockworkRatvar"));

                // Ванильные MobRatvarSpawn / MobRatvar не спавнились.
                var metaQuery = entMan.EntityQueryEnumerator<MetaDataComponent>();
                while (metaQuery.MoveNext(out _, out var meta))
                {
                    var protoId = meta.EntityPrototype?.ID;
                    Assert.That(protoId, Is.Not.EqualTo("MobRatvarSpawn"));
                    Assert.That(protoId, Is.Not.EqualTo("MobRatvar"));
                }
            });

            // Этап 1 (T + 0.35 с): первое объявление ЦК.
            await pair.RunSeconds(0.3f);
            await server.WaitAssertion(() =>
            {
                Assert.That(rule.ApocalypseStage, Is.GreaterThanOrEqualTo(ClockworkApocalypseStage.Warning));
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            });

            // Этап 2 (T + 0.5 с): переключение на код Дельта.
            await pair.RunSeconds(0.3f);
            await server.WaitAssertion(() =>
            {
                Assert.That(rule.ApocalypseStage, Is.GreaterThanOrEqualTo(ClockworkApocalypseStage.Delta));
                var alertComp = entMan.GetComponent<AlertLevelComponent>(stationUid);
                Assert.That(alertComp.CurrentAlertLevel, Is.EqualTo(rule.ApocalypseAlertLevel));
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            });

            // Этап 3 (T + 0.8 с): старт кульминации.
            await pair.RunSeconds(0.3f);
            await server.WaitAssertion(() =>
            {
                Assert.That(rule.ApocalypseStage, Is.GreaterThanOrEqualTo(ClockworkApocalypseStage.Climax));
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            });

            // Середина кульминации (+0.65 с): волна и вспышка пройдены, раунд ещё идёт.
            await pair.RunSeconds(0.8f);
            await server.WaitAssertion(() =>
            {
                Assert.That(rule.ApocalypseStage, Is.EqualTo(ClockworkApocalypseStage.Flash));
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));

                // После вспышки полы грида пакетно обращены в FloorBrass.
                var tileRef = mapSys.GetTileRef(map.Grid.Owner, map.Grid.Comp, mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp, coords));
                var tileDef = (ContentTileDefinition)tileDefMan[tileRef.Tile.TypeId];
                Assert.That(tileDef.ID, Is.EqualTo("FloorBrass"));
            });

            // Завершение кульминации (+1.0 с): EndRound() -> PostRound, но эмбиент и шейдер НЕ выключаются!
            await pair.RunSeconds(0.5f);
            EntityUid? postRoundAmbient = null;
            await server.WaitAssertion(() =>
            {
                Assert.That(rule.ApocalypseStage, Is.EqualTo(ClockworkApocalypseStage.Finished));
                Assert.That(rule.ApocalypseActive, Is.False);
                Assert.That(rule.ApocalypseAmbientStream, Is.Not.Null);
                Assert.That(entMan.EntityExists(rule.ApocalypseAmbientStream!.Value), Is.True);
                postRoundAmbient = rule.ApocalypseAmbientStream;
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            });

            // После CCVars.RoundRestartTime (0.5 с, гораздо быстрее 15 с) раунд перезапускается в лобби и эмбиент останавливается.
            for (var i = 0; i < 40; i++)
            {
                await pair.RunTicksSync(5);
                if (ticker.RunLevel == GameRunLevel.PreRoundLobby)
                    break;
            }

            await server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                if (postRoundAmbient != null)
                    Assert.That(entMan.EntityExists(postRoundAmbient.Value), Is.False);
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                config.SetCVar(CCVars.RoundRestartTime, originalRestartTime);
                config.SetCVar(CCVars.GameLobbyEnabled, originalLobbyEnabled);
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 5: Если SunriseRatvarJusticiar удалён до старта кульминации (T + 90 с),
    /// фаза apocalypse завершается без NRE, переходит в отбой угрозы и запрашивает безотзывный шаттл.
    /// </summary>
    [Test]
    public async Task ArkApocalypseRatvarRemovedBeforeClimaxTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var roundEnd = server.System<RoundEndSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();
        var timing = server.ResolveDependency<IGameTiming>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid ruleEnt = default;
        ClockworkCultRuleComponent rule = default!;
        EntityUid ratvarUid = default;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, coords, 2);

            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            rule = entMan.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
            rule.Stage = ClockworkCultStage.HasRisen;
            rule.ApocalypseStage1Delay = 0.1f;
            rule.ApocalypseDeltaDelay = 0.2f;
            rule.ApocalypseClimaxDelay = 0.4f;
            rule.ApocalypseActive = true;
            rule.ApocalypseStage = ClockworkApocalypseStage.Presence;
            rule.ApocalypseStartTime = timing.CurTime;

            ratvarUid = entMan.SpawnEntity("SunriseRatvarJusticiar", coords);
            rule.ActiveRatvar = ratvarUid;

            // Удаляем Ратвара до наступления ApocalypseClimaxDelay.
            entMan.DeleteEntity(ratvarUid);
        });

        await pair.RunSeconds(0.6f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ApocalypseActive, Is.False);
            Assert.That(rule.ApocalypseStage, Is.EqualTo(ClockworkApocalypseStage.Finished));
            Assert.That(rule.ActiveRatvar, Is.Null);
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(roundEnd.IsRoundEndRequested(), Is.True);
            Assert.That(roundEnd.CantRecall, Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 6: Команда clockwork_test_ark (TryRunTestArkSetup) корректно расчищает внутренние препятствия 3×3
    /// в том же тике (через Del), не ломая внешние стены, призывает Сердце, снимает 3 печати и запускает Ковчег.
    /// </summary>
    [Test]
    public async Task ClockworkTestArkCommandSetupTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var heartSys = server.System<HeartOfRatvarSystem>();
        var ruleSys = server.System<ClockworkCultRuleSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, coords, 5);

            // Ставим внутренние препятствия прямо в 3×3 зоне, как в реальном отсеке станции.
            entMan.SpawnEntity("WallSolid", coords.Offset(new Vector2(1, 0)));
            entMan.SpawnEntity("Table", coords.Offset(new Vector2(0, 1)));

            var player = entMan.SpawnEntity("MobHuman", coords);
            var ok = heartSys.TryRunTestArkSetup(player, 20f, 0.25f, out var report, out var error);
            Assert.That(ok, Is.True, error);
            Assert.That(report, Is.Not.Empty);

            var rule = ruleSys.GetRule();
            Assert.That(rule, Is.Not.Null);
            Assert.That(rule!.Stage, Is.EqualTo(ClockworkCultStage.SummoningArk));
            Assert.That(rule.ActiveArk, Is.Not.Null);
            Assert.That(entMan.EntityExists(rule.ActiveArk!.Value), Is.True);

            var arkComp = entMan.GetComponent<ArkOfClockworkJusticarComponent>(rule.ActiveArk.Value);
            Assert.That(arkComp.CountdownDuration, Is.EqualTo(TimeSpan.FromSeconds(20)));

            entMan.DeleteEntity(rule.ActiveArk.Value);

            var ruleQuery = entMan.EntityQueryEnumerator<ClockworkCultRuleComponent>();
            while (ruleQuery.MoveNext(out var ruleUid, out _))
            {
                entMan.DeleteEntity(ruleUid);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 7: Каноничная реплика пробуждения Ратвара, спавн анимаций конвертации (с TimedDespawn)
    /// при ConvertArea(..., playEffect: true) и отсутствие спавна тысяч эффектов при playEffect: false / StartStationConversion.
    /// </summary>
    [Test]
    public async Task ClockworkWorldConversionEffectsAndBulkGuardTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var worldConv = server.System<WorldConversionSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var bulkCoords = coords.Offset(new Vector2(20, 0));

        await server.WaitAssertion(() =>
        {
            var risenText = Loc.GetString("clockwork-ratvar-has-risen-announcement");
            Assert.That(risenText, Is.Not.Empty);
            Assert.That(risenText, Is.Not.EqualTo("clockwork-ratvar-has-risen-announcement"));

            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, coords, 3, floorId: "FloorSteel");
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, bulkCoords, 3);

            // Размещаем стены и окно для конверсии с эффектами.
            entMan.SpawnEntity("WallSolid", coords.Offset(new Vector2(1, 0)));
            entMan.SpawnEntity("WallSolid", coords.Offset(new Vector2(-1, 0)));
            entMan.SpawnEntity("Window", coords.Offset(new Vector2(0, 1)));
            entMan.SpawnEntity("Airlock", coords.Offset(new Vector2(0, -1)));

            // Несколько вызовов с учётом вероятности 0.2 гарантируют конверсию полов/стен.
            for (var i = 0; i < 15; i++)
            {
                worldConv.ConvertArea(coords, 2.5f, "ClockworkWorldConversion", playEffect: true);
            }

            var effectCount = 0;
            var metaQuery = entMan.EntityQueryEnumerator<MetaDataComponent>();
            while (metaQuery.MoveNext(out var uid, out var meta))
            {
                var id = meta.EntityPrototype?.ID;
                if (id is "SunriseClockworkFloorConvertEffect"
                    or "SunriseClockworkWallConvertEffect"
                    or "SunriseClockworkDoorConvertEffect"
                    or "SunriseClockworkWindowConvertEffect"
                    or "SunriseClockworkGearConvertEffect")
                {
                    effectCount++;
                    Assert.That(entMan.HasComponent<TimedDespawnComponent>(uid), Is.True);
                    if (id == "SunriseClockworkFloorConvertEffect")
                        Assert.That(entMan.HasComponent<PointLightComponent>(uid), Is.True);
                }
            }

            Assert.That(effectCount, Is.GreaterThan(0));
        });

        // Спустя ~0.95с все временные эффекты конверсии (lifetime = 0.78) должны автоматически удалиться.
        await pair.RunSeconds(0.95f);

        await server.WaitAssertion(() =>
        {
            var remainingEffects = 0;
            var metaQuery = entMan.EntityQueryEnumerator<MetaDataComponent>();
            while (metaQuery.MoveNext(out _, out var meta))
            {
                var id = meta.EntityPrototype?.ID;
                if (id is "SunriseClockworkFloorConvertEffect"
                    or "SunriseClockworkWallConvertEffect"
                    or "SunriseClockworkDoorConvertEffect"
                    or "SunriseClockworkWindowConvertEffect"
                    or "SunriseClockworkGearConvertEffect")
                {
                    remainingEffects++;
                }
            }

            Assert.That(remainingEffects, Is.EqualTo(0));

            // Проверка защиты производительности: при playEffect: false и StartStationConversion эффекты НЕ спавнятся.
            entMan.SpawnEntity("WallSolid", bulkCoords.Offset(new Vector2(1, 0)));
            for (var i = 0; i < 15; i++)
            {
                worldConv.ConvertArea(bulkCoords, 2f, "ClockworkWorldConversion", playEffect: false);
            }

            worldConv.StartStationConversion(map.MapId, "ClockworkWorldConversion");

            var bulkEffects = 0;
            var afterBulkQuery = entMan.EntityQueryEnumerator<MetaDataComponent>();
            while (afterBulkQuery.MoveNext(out _, out var meta))
            {
                var id = meta.EntityPrototype?.ID;
                if (id is "SunriseClockworkFloorConvertEffect"
                    or "SunriseClockworkWallConvertEffect"
                    or "SunriseClockworkDoorConvertEffect"
                    or "SunriseClockworkWindowConvertEffect"
                    or "SunriseClockworkGearConvertEffect")
                {
                    bulkEffects++;
                }
            }

            Assert.That(bulkEffects, Is.EqualTo(0));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 8: Массовая конверсия StartStationConversion не падает с InvalidOperationException,
    /// пакетно меняет полы, порционно конвертирует стены (обычные/укреплённые), окна (в т.ч. directional с поворотом),
    /// мебель и шлюзы через очередь без превращения стен в шестерни и без спавна тысяч эффектов.
    /// </summary>
    [Test]
    public async Task StartStationConversionNoCrashAndFullMappingTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var worldConv = server.System<WorldConversionSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid player = default;
        EntityUid indestructibleWall = default;
        EntityCoordinates dirWindowCoords = default;
        var dirWindowRot = Angle.FromDegrees(90);

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, coords, 15);
            player = entMan.SpawnEntity("MobHuman", coords);

            // Ближние и дальние кольца от эпицентра (coords).
            entMan.SpawnEntity("WallSolid", coords.Offset(new Vector2(1, 0)));
            entMan.SpawnEntity("WallReinforced", coords.Offset(new Vector2(2, 0)));
            entMan.SpawnEntity("WallPlastitanium", coords.Offset(new Vector2(11, 0)));
            entMan.SpawnEntity("ReinforcedWindow", coords.Offset(new Vector2(-1, 0)));

            dirWindowCoords = coords.Offset(new Vector2(-10, 0));
            var dirWindow = entMan.SpawnEntity("WindowDirectional", dirWindowCoords);
            xformSys.SetLocalRotation(dirWindow, dirWindowRot);

            entMan.SpawnEntity("Table", coords.Offset(new Vector2(0, 1)));
            entMan.SpawnEntity("Chair", coords.Offset(new Vector2(0, 2)));
            entMan.SpawnEntity("BenchComfy", coords.Offset(new Vector2(0, 9)));
            entMan.SpawnEntity("SofaMiddle", coords.Offset(new Vector2(1, 12)));
            entMan.SpawnEntity("Airlock", coords.Offset(new Vector2(0, -1)));
            indestructibleWall = entMan.SpawnEntity("WallPlastitaniumIndestructible", coords.Offset(new Vector2(0, -11)));

            // Запуск круговой волны не должен бросать InvalidOperationException.
            var epicenter = xformSys.ToMapCoordinates(coords).Position;
            worldConv.StartStationConversionWave(map.MapId, epicenter, "ClockworkWorldConversion", targetDurationSeconds: 1f);
        });

        await WaitForConversion(pair, worldConv);

        await server.WaitAssertion(() =>
        {
            var nearTile = mapSys.GetTileRef(map.Grid.Owner, map.Grid.Comp, mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp, coords));
            Assert.That(((ContentTileDefinition)tileDefMan[nearTile.Tile.TypeId]).ID, Is.EqualTo("FloorBrass"));

            var farTile = mapSys.GetTileRef(map.Grid.Owner, map.Grid.Comp, mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp, coords.Offset(new Vector2(12, 0))));
            Assert.That(((ContentTileDefinition)tileDefMan[farTile.Tile.TypeId]).ID, Is.EqualTo("FloorBrass"));
            var wallClockCount = 0;
            var wallClockReinfCount = 0;
            var windowClockCount = 0;
            var dirWindowClockCount = 0;
            var tableBrassCount = 0;
            var chairBrassCount = 0;
            var airlockCount = 0;
            var gearCount = 0;
            var effectCount = 0;
            Angle? convertedDirRot = null;

            var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (xform.MapID != map.MapId)
                    continue;

                var id = meta.EntityPrototype?.ID;
                switch (id)
                {
                    case "WallClock":
                        wallClockCount++;
                        break;
                    case "WallClockReinforced":
                        wallClockReinfCount++;
                        break;
                    case "WindowClockwork":
                        windowClockCount++;
                        break;
                    case "SunriseWindowClockworkDirectional":
                        dirWindowClockCount++;
                        convertedDirRot = xform.LocalRotation;
                        break;
                    case "TableBrass":
                        tableBrassCount++;
                        break;
                    case "ChairBrass":
                        chairBrassCount++;
                        break;
                    case "PinionAirlock":
                        airlockCount++;
                        break;
                    case "SunriseWallGear":
                        gearCount++;
                        break;
                    case "SunriseClockworkFloorConvertEffect":
                    case "SunriseClockworkWallConvertEffect":
                    case "SunriseClockworkDoorConvertEffect":
                    case "SunriseClockworkWindowConvertEffect":
                    case "SunriseClockworkGearConvertEffect":
                        effectCount++;
                        break;
                }
            }

            Assert.That(wallClockCount, Is.EqualTo(1));
            Assert.That(wallClockReinfCount, Is.EqualTo(2));
            Assert.That(windowClockCount, Is.EqualTo(1));
            Assert.That(dirWindowClockCount, Is.EqualTo(1));
            Assert.That(convertedDirRot, Is.EqualTo(dirWindowRot));
            Assert.That(tableBrassCount, Is.EqualTo(1));
            Assert.That(chairBrassCount, Is.EqualTo(3));
            Assert.That(airlockCount, Is.EqualTo(1));
            Assert.That(gearCount, Is.EqualTo(0));
            Assert.That(effectCount, Is.EqualTo(0));
            Assert.That(entMan.EntityExists(indestructibleWall), Is.True);
            Assert.That(entMan.EntityExists(player), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 9: Аура Ратвара — взгляд оглушает не-культиста в прямой видимости (≤ 8 тайлов),
    /// а в радиусе 5 тайлов живой не-культист без игрока распыляется, киборг обращается в заводного киборга,
    /// тогда как культист-гуманоид, мародёр и когскараб имеют иммунитет, мёртвый не-культист не выдёргивает призрака,
    /// а таймеры <c>NextConsume</c> и <c>NextConversion</c> инициализируются с задержкой.
    /// </summary>
    [Test]
    public async Task RatvarAuraMesmerizeAndConsumeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var mobStateSys = server.System<Content.Shared.Mobs.Systems.MobStateSystem>();
        var dmgSys = server.System<DamageableSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();
        var timing = server.ResolveDependency<IGameTiming>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid ratvarUid = default;
        EntityUid nearHeathen = default;
        EntityUid farHeathen = default;
        EntityUid nearCultist = default;
        EntityUid deadMindHeathen = default;
        EntityUid deadMindId = default;
        EntityUid critClik = default;
        EntityUid borgUid = default;
        EntityUid marauderUid = default;
        EntityUid scarabUid = default;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, coords, 9);

            ratvarUid = entMan.SpawnEntity("SunriseRatvarJusticiar", coords);
            var ratvarComp = entMan.GetComponent<RatvarJusticiarComponent>(ratvarUid);

            // При спавне таймеры ауры инициализируются с начальной задержкой, а не TimeSpan.Zero.
            Assert.That(ratvarComp.NextConsume, Is.GreaterThan(timing.CurTime));
            Assert.That(ratvarComp.NextConversion, Is.GreaterThan(timing.CurTime));

            ratvarComp.MoveSpeed = 0f;
            ratvarComp.NextMesmerize = timing.CurTime;
            ratvarComp.NextConsume = timing.CurTime;

            nearHeathen = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(2, 0)));
            farHeathen = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(7, 0)));
            nearCultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 1)));
            Assert.That(cultistSys.TryConvertCultist(nearCultist, giveConversionItem: false), Is.True);

            deadMindHeathen = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(-1, 1)));
            deadMindId = mindSys.CreateMind(null, "DeadHeathenMind");
            mindSys.TransferTo(deadMindId, deadMindHeathen, ghostCheckOverride: true);
            mobStateSys.ChangeMobState(deadMindHeathen, Content.Shared.Mobs.MobState.Dead);

            critClik = entMan.SpawnEntity("SunriseMobClockworkIan", coords.Offset(new Vector2(-1, -1)));
            dmgSys.TryChangeDamage(critClik, new DamageSpecifier { DamageDict = { ["Blunt"] = 85 } }, true);

            borgUid = entMan.SpawnEntity("PlayerBorgBattery", coords.Offset(new Vector2(0, 3)));
            marauderUid = entMan.SpawnEntity("SunriseMobClockworkMarauder", coords.Offset(new Vector2(-2, 0)));
            scarabUid = entMan.SpawnEntity("SunriseMobCogscarab", coords.Offset(new Vector2(0, -2)));
        });

        await pair.RunSeconds(1.2f);

        await server.WaitAssertion(() =>
        {
            // Ближний неверный без игрока в радиусе 5 тайлов распылён/удалён.
            Assert.That(entMan.EntityExists(nearHeathen), Is.False);
            // Союзный культист в радиусе поглощения не пострадал.
            Assert.That(entMan.EntityExists(nearCultist), Is.True);
            // Мёртвый неверный не получил перенос разума в новое заводное тело (разум остался в мозге/исходном теле, не у культиста).
            var deadMindComp = entMan.GetComponent<MindComponent>(deadMindId);
            Assert.That(
                deadMindComp.OwnedEntity == null ||
                (!entMan.HasComponent<ClockworkCultistComponent>(deadMindComp.OwnedEntity.Value) &&
                 !entMan.HasComponent<ClockworkMarauderComponent>(deadMindComp.OwnedEntity.Value) &&
                 !entMan.HasComponent<CogscarabComponent>(deadMindComp.OwnedEntity.Value) &&
                 !entMan.HasComponent<ClockworkBorgComponent>(deadMindComp.OwnedEntity.Value)),
                Is.True);
            // Заводной Иан в Critical вылечен аурой Ратвара.
            Assert.That(entMan.EntityExists(critClik), Is.True);
            Assert.That(dmgSys.GetTotalDamage(critClik).Float(), Is.LessThan(85f));
            // Дальний неверный на 7 тайлах жив и оглушён взглядом Ратвара.
            Assert.That(entMan.EntityExists(farHeathen), Is.True);
            Assert.That(entMan.HasComponent<StunnedComponent>(farHeathen), Is.True);
            // Киборг в 3 тайлах полностью обращён в заводного.
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(borgUid), Is.True);
            Assert.That(entMan.HasComponent<ClockworkBorgComponent>(borgUid), Is.True);
            // Заводные служители не пострадали.
            Assert.That(entMan.EntityExists(marauderUid), Is.True);
            Assert.That(entMan.EntityExists(scarabUid), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 10: Финальная волна конвертации (<c>applyEntityEffects: true</c>) обращает обычных неверных в латунные статуи,
    /// носители MindShield и священники сопротивляются (получают урон и нокдаун без окаменения),
    /// культисты и когскарабы не затрагиваются, а киборги и ИИ конвертируются в культ Ратвара.
    /// </summary>
    [Test]
    public async Task FinalWaveBrassPetrificationAndResistanceTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var worldConv = server.System<WorldConversionSystem>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var containerSys = server.System<Robust.Shared.Containers.SharedContainerSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid normalHeathen = default;
        EntityUid mindShieldHeathen = default;
        EntityUid chaplain = default;
        EntityUid cultist = default;
        EntityUid borgUid = default;
        EntityUid scarabUid = default;
        EntityUid aiCoreUid = default;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, coords, 4);

            normalHeathen = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 0)));
            mindShieldHeathen = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(-1, 0)));
            entMan.EnsureComponent<MindShieldComponent>(mindShieldHeathen);

            chaplain = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0, 1)));
            entMan.EnsureComponent<BibleUserComponent>(chaplain);

            cultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0, -1)));
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            borgUid = entMan.SpawnEntity("PlayerBorgBattery", coords.Offset(new Vector2(2, 0)));
            scarabUid = entMan.SpawnEntity("SunriseMobCogscarab", coords.Offset(new Vector2(-2, 0)));

            aiCoreUid = entMan.SpawnEntity("PlayerStationAi", coords.Offset(new Vector2(0, 2)));
            var aiBrain = entMan.SpawnEntity("StationAiBrain", coords);
            var (aiMind, _) = mindSys.CreateMind(null, "WaveAiMind");
            mindSys.TransferTo(aiMind, aiBrain, ghostCheckOverride: true);
            var aiSlot = containerSys.GetContainer(aiCoreUid, Content.Shared.Silicons.StationAi.StationAiCoreComponent.Container);
            containerSys.Insert(aiBrain, aiSlot);

            var epicenter = xformSys.GetWorldPosition(map.Grid.Owner);
            worldConv.StartStationConversionWave(
                map.MapId,
                epicenter,
                "ClockworkWorldConversion",
                targetDurationSeconds: 1f,
                applyEntityEffects: true);
        });

        await WaitForConversion(pair, worldConv);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ClockworkBrassPetrifiedComponent>(normalHeathen), Is.True);
            Assert.That(entMan.HasComponent<ClockworkBrassPetrifiedComponent>(mindShieldHeathen), Is.False);
            Assert.That(entMan.HasComponent<ClockworkBrassPetrifiedComponent>(chaplain), Is.False);
            Assert.That(entMan.HasComponent<ClockworkBrassPetrifiedComponent>(cultist), Is.False);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(borgUid), Is.True);
            Assert.That(entMan.HasComponent<ClockworkBorgComponent>(borgUid), Is.True);
            Assert.That(entMan.HasComponent<ClockworkBrassPetrifiedComponent>(scarabUid), Is.False);
            Assert.That(entMan.HasComponent<Content.Shared.Emp.EmpDisabledComponent>(scarabUid), Is.False);
            Assert.That(entMan.HasComponent<ClockworkConvertedAiCoreComponent>(aiCoreUid), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 11: Конверсия животных в заводные формы (мышь -> заводная мышь, Иан -> Кли-к):
    /// в ближней ауре Ратвара мыши и корги обращаются с эффектом перековки, а уже обращённые лечатся и не пересоздаются;
    /// в финальной волне они также обращаются с сохранением и переносом разума (Mind), не окаменевают и не накручивают счётчик культистов.
    /// </summary>
    [Test]
    public async Task ClockworkAnimalsConversionAndMindTransferTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var worldConv = server.System<WorldConversionSystem>();
        var ruleSys = server.System<ClockworkCultRuleSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var dmgSys = server.System<DamageableSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var tileDefMan = server.ResolveDependency<ITileDefinitionManager>();
        var timing = server.ResolveDependency<IGameTiming>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid ratvarUid = default;
        EntityUid auraMouse = default;
        EntityUid auraIan = default;
        EntityUid existingClik = default;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tileDefMan, map.Grid, coords, 9);

            ratvarUid = entMan.SpawnEntity("SunriseRatvarJusticiar", coords);
            var ratvarComp = entMan.GetComponent<RatvarJusticiarComponent>(ratvarUid);
            ratvarComp.MoveSpeed = 0f;
            ratvarComp.NextConsume = timing.CurTime;

            auraMouse = entMan.SpawnEntity("MobMouse", coords.Offset(new Vector2(2, 0)));
            auraIan = entMan.SpawnEntity("MobCorgiIan", coords.Offset(new Vector2(-2, 0)));
            existingClik = entMan.SpawnEntity("SunriseMobClockworkIan", coords.Offset(new Vector2(0, 2)));
            dmgSys.TryChangeDamage(existingClik, new DamageSpecifier { DamageDict = { ["Blunt"] = 25 } }, true);
        });

        await pair.RunSeconds(1.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(auraMouse), Is.False);
            Assert.That(entMan.EntityExists(auraIan), Is.False);
            Assert.That(entMan.EntityExists(existingClik), Is.True);
            Assert.That(dmgSys.GetTotalDamage(existingClik).Float(), Is.EqualTo(0f));

            var mouseCount = 0;
            var clikCount = 0;
            var query = entMan.EntityQueryEnumerator<ClockworkAnimalComponent, MetaDataComponent>();
            while (query.MoveNext(out _, out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "SunriseMobClockworkMouse")
                    mouseCount++;
                else if (meta.EntityPrototype?.ID == "SunriseMobClockworkIan")
                    clikCount++;
            }

            Assert.That(mouseCount, Is.EqualTo(1));
            Assert.That(clikCount, Is.EqualTo(2));
            Assert.That(ruleSys.GetAliveCultistsCount(), Is.EqualTo(0));

            // Убираем Ратвара и тестируем финальную волну с переносом Mind у мыши.
            entMan.QueueDeleteEntity(ratvarUid);
        });

        await pair.RunSeconds(0.1f);

        EntityUid waveMouse = default;
        EntityUid waveOldIan = default;
        EntityUid mouseMindId = default;

        await server.WaitAssertion(() =>
        {
            waveMouse = entMan.SpawnEntity("MobMouse1", coords.Offset(new Vector2(3, 0)));
            waveOldIan = entMan.SpawnEntity("MobCorgiIanOld", coords.Offset(new Vector2(-3, 0)));

            mouseMindId = mindSys.CreateMind(null, "ClockMouseTest");
            mindSys.TransferTo(mouseMindId, waveMouse, ghostCheckOverride: true);

            var epicenter = xformSys.GetWorldPosition(map.Grid.Owner);
            worldConv.StartStationConversionWave(
                map.MapId,
                epicenter,
                "ClockworkWorldConversion",
                targetDurationSeconds: 0.35f,
                applyEntityEffects: true);
        });

        await pair.RunSeconds(0.8f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(waveMouse), Is.False);
            Assert.That(entMan.EntityExists(waveOldIan), Is.False);

            var mindComp = entMan.GetComponent<MindComponent>(mouseMindId);
            Assert.That(mindComp.OwnedEntity, Is.Not.Null);
            var ownedMouse = mindComp.OwnedEntity!.Value;
            Assert.That(entMan.EntityExists(ownedMouse), Is.True);
            Assert.That(entMan.GetComponent<MetaDataComponent>(ownedMouse).EntityPrototype?.ID, Is.EqualTo("SunriseMobClockworkMouse"));
            Assert.That(entMan.HasComponent<ClockworkAnimalComponent>(ownedMouse), Is.True);
            Assert.That(entMan.HasComponent<ClockworkBrassPetrifiedComponent>(ownedMouse), Is.False);
            Assert.That(ruleSys.GetAliveCultistsCount(), Is.EqualTo(0));
        });

        await pair.CleanReturnAsync();
    }
}
