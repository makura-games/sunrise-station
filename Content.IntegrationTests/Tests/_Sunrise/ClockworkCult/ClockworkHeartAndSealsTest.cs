using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.Buckle.Systems;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.RadialSelector;
using Content.Shared.Bible.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Pinpointer;
using Content.Shared.Speech.Muting;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkHeartAndSealsTest
{
    private static readonly EntProtoId ClockworkGameRuleProtoId = "ClockworkCult";
    private static readonly EntProtoId AltarProtoId = "SunriseAltarCredence";
    private static readonly EntProtoId HeartProtoId = "SunriseHeartOfRatvar";
    private static readonly EntProtoId ShardProtoId = "SunriseStrangeShard";

    private static void EnsureFloor3x3(SharedMapSystem mapSys, Entity<MapGridComponent> grid, EntityCoordinates center)
    {
        var centerTile = mapSys.CoordinatesToTile(grid.Owner, grid.Comp, center);
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                mapSys.SetTile(grid.Owner, grid.Comp, centerTile + new Vector2i(dx, dy), new Tile(1));
            }
        }
    }

    /// <summary>
    /// Тест 1: Призыв Сердца на Алтаре, спавн 3 деталей и 3 пинпоинтеров, запрет второго Сердца, проверка RadialSelector UI.
    /// </summary>
    [Test]
    public async Task SummonHeartSpawnsPartsAndBlocksDuplicateTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var uiSys = server.System<SharedUserInterfaceSystem>();
        var mapSys = server.System<SharedMapSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        await server.WaitAssertion(() =>
        {
            EnsureFloor3x3(mapSys, map.Grid, coords);
            var ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            Assert.That(entMan.TryGetComponent<ClockworkCultRuleComponent>(ruleEnt, out var rule), Is.True);
            rule!.Stage = ClockworkCultStage.NeedHeart;
            rule.RitualZones.Clear();

            var cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            var altar = entMan.SpawnEntity(AltarProtoId, coords);
            Assert.That(entMan.TryGetComponent<ClockworkAltarComponent>(altar, out var altarComp), Is.True);
            var summonShard = entMan.SpawnEntity(ShardProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, summonShard), Is.True);

            // Стена в квадрате 3×3 вокруг Алтаря блокирует призыв Сердца.
            var blockingWall = entMan.SpawnEntity("WallSolid", coords.Offset(new Vector2(1, 0)));
            Assert.That(heartSys.CanSummonHeartOnAltar((altar, altarComp!), summonShard, cultist, quiet: true), Is.False);
            entMan.DeleteEntity(blockingWall);

            // На свободной площадке 3×3 завершаем призыв Сердца осколком -> осколок поглощён.
            Assert.That(heartSys.TryCompleteSummonHeartWithShard(altar, summonShard, cultist), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(summonShard), Is.True);
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.BreakSeals));
            Assert.That(rule.ActiveHeart, Is.Not.Null);

            var heartUid = rule.ActiveHeart!.Value;
            Assert.That(entMan.TryGetComponent<HeartOfRatvarComponent>(heartUid, out var heartComp), Is.True);
            Assert.That(heartComp!.TotalCurses, Is.EqualTo(3));

            // Проверяем UI-ключ RadialSelector на Сердце.
            Assert.That(uiSys.HasUi(heartUid, RadialSelectorUiKey.Key), Is.True);

            // Проверяем спавн 3 деталей (Dial, Upper, Lower) и 3 пинпоинтеров.
            var parts = entMan.EntityQuery<ClockworkPartComponent>().ToList();
            Assert.That(parts.Select(p => p.PartType).Distinct().Count(), Is.EqualTo(3));

            var pinpointers = entMan.EntityQuery<ClockworkPinpointerComponent>().ToList();
            Assert.That(pinpointers.Count, Is.EqualTo(altarComp.PinpointerSpawnCount));

            // Повторный призыв при уже активном Сердце запрещён.
            rule.Stage = ClockworkCultStage.NeedHeart;
            var secondAltar = entMan.SpawnEntity(AltarProtoId, coords);
            var secondShard = entMan.SpawnEntity(ShardProtoId, coords);
            Assert.That(entMan.TryGetComponent<ClockworkAltarComponent>(secondAltar, out var secondAltarComp), Is.True);
            Assert.That(heartSys.CanSummonHeartOnAltar((secondAltar, secondAltarComp!), secondShard, cultist, quiet: true), Is.False);

            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 2: Разрушение Сердца до Ковчега откатывает стадию к NeedHeart и безопасно удаляет оставшиеся детали.
    /// </summary>
    [Test]
    public async Task HeartDestructionRollsBackToNeedHeartAndClearsPartsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var damageSys = server.System<DamageableSystem>();
        var mapSys = server.System<SharedMapSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        ClockworkCultRuleComponent rule = default!;
        EntityUid ruleEnt = default;
        EntityUid heartUid = default;

        await server.WaitAssertion(() =>
        {
            EnsureFloor3x3(mapSys, map.Grid, coords);
            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            Assert.That(entMan.TryGetComponent(ruleEnt, out rule!), Is.True);
            rule.Stage = ClockworkCultStage.NeedHeart;
            rule.RitualZones.Clear();

            var cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            var altar = entMan.SpawnEntity(AltarProtoId, coords);
            var summonShard = entMan.SpawnEntity(ShardProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, summonShard), Is.True);
            Assert.That(heartSys.TryCompleteSummonHeartWithShard(altar, summonShard, cultist), Is.True);
            heartUid = rule.ActiveHeart!.Value;

            // Наносим фатальный урон Сердцу (3000+ HP).
            var fatalDamage = new DamageSpecifier();
            fatalDamage.DamageDict["Blunt"] = 5000;
            damageSys.TryChangeDamage(heartUid, fatalDamage, ignoreResistances: true);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedHeart));
            Assert.That(rule.ActiveHeart, Is.Null);
            Assert.That(rule.RemainingSeals, Is.EqualTo(3));
            Assert.That(entMan.EntityQuery<ClockworkPartComponent>().Any(), Is.False);
            Assert.That(entMan.EntityQuery<ArkOfClockworkJusticarComponent>().Any(), Is.False);
            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 3: Порядок доставки деталей (Upper запрещён до Dial), ожог не-культиста, переключение режимов пинпоинтера,
    /// установка всех 3 деталей -> NeedsSummoning -> ручной запуск Ковчега Осколком за 250 энергии.
    /// </summary>
    [Test]
    public async Task PartsDeliveryOrderNonCultistBurnPinpointerAndArkActivationTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var damageSys = server.System<DamageableSystem>();
        var mapSys = server.System<SharedMapSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        await server.WaitAssertion(() =>
        {
            EnsureFloor3x3(mapSys, map.Grid, coords);
            var ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            Assert.That(entMan.TryGetComponent<ClockworkCultRuleComponent>(ruleEnt, out var rule), Is.True);
            rule!.Stage = ClockworkCultStage.NeedHeart;
            rule.RitualZones.Clear();
            rule.ClockworkPower = 0;

            var cultist = entMan.SpawnEntity("MobHuman", coords);
            var heathen = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            var altar = entMan.SpawnEntity(AltarProtoId, coords);
            var summonShard = entMan.SpawnEntity(ShardProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, summonShard), Is.True);
            Assert.That(heartSys.TryCompleteSummonHeartWithShard(altar, summonShard, cultist), Is.True);

            var heartUid = rule.ActiveHeart!.Value;
            var heartComp = entMan.GetComponent<HeartOfRatvarComponent>(heartUid);

            EntityUid dialUid = default;
            EntityUid upperUid = default;
            EntityUid lowerUid = default;

            var partQuery = entMan.EntityQueryEnumerator<ClockworkPartComponent>();
            while (partQuery.MoveNext(out var uid, out var part))
            {
                xformSys.SetCoordinates(uid, coords);
                if (part.PartType == ClockworkPartType.Dial) dialUid = uid;
                else if (part.PartType == ClockworkPartType.Upper) upperUid = uid;
                else if (part.PartType == ClockworkPartType.Lower) lowerUid = uid;
            }

            Assert.That(dialUid.IsValid() && upperUid.IsValid() && lowerUid.IsValid(), Is.True);

            // Не-культист пытается взять Upper -> получает ожоговый урон и роняет предмет.
            var heathenDamageBefore = damageSys.GetAllDamage(heathen).GetTotal();
            handsSys.TryPickupAnyHand(heathen, upperUid);
            var heathenDamageAfter = damageSys.GetAllDamage(heathen).GetTotal();
            Assert.That(heathenDamageAfter, Is.GreaterThan(heathenDamageBefore));
            Assert.That(handsSys.IsHolding(heathen, upperUid), Is.False);

            // Пинпоинтер активируется (IsActive == true) и циклически переключает режимы Dial -> Upper -> Lower.
            var pinQuery = entMan.EntityQueryEnumerator<ClockworkPinpointerComponent, PinpointerComponent>();
            Assert.That(pinQuery.MoveNext(out var pinUid, out var clockPin, out var pinComp), Is.True);

            Assert.That(heartSys.TryCyclePinpointerMode((pinUid, clockPin), cultist), Is.True);
            Assert.That(pinComp.IsActive, Is.True);
            Assert.That(clockPin.TargetMode, Is.EqualTo(ClockworkPartType.Dial));
            Assert.That(pinComp.Target, Is.EqualTo(dialUid));

            Assert.That(heartSys.TryCyclePinpointerMode((pinUid, clockPin), cultist), Is.True);
            Assert.That(pinComp.IsActive, Is.True);
            Assert.That(clockPin.TargetMode, Is.EqualTo(ClockworkPartType.Upper));
            Assert.That(pinComp.Target, Is.EqualTo(upperUid));

            Assert.That(heartSys.TryCyclePinpointerMode((pinUid, clockPin), cultist), Is.True);
            Assert.That(pinComp.IsActive, Is.True);
            Assert.That(clockPin.TargetMode, Is.EqualTo(ClockworkPartType.Lower));
            Assert.That(pinComp.Target, Is.EqualTo(lowerUid));

            // Анти-софтлок: вылетевшая с грида деталь возвращается обратно на грид станции.
            var spaceCoords = new Robust.Shared.Map.MapCoordinates(new System.Numerics.Vector2(500, 500), map.MapId);
            xformSys.SetMapCoordinates(lowerUid, spaceCoords);
            Assert.That(entMan.GetComponent<TransformComponent>(lowerUid).GridUid, Is.Null);
            heartSys.CheckPartsStationBounds();
            Assert.That(entMan.GetComponent<TransformComponent>(lowerUid).GridUid, Is.EqualTo(map.Grid.Owner));

            // Запрет установки Upper до Dial.
            var upperPart = entMan.GetComponent<ClockworkPartComponent>(upperUid);
            Assert.That(heartSys.CanStartInstallPart((heartUid, heartComp), (upperUid, upperPart), cultist, quiet: true), Is.False);

            // Устанавливаем Dial -> открывается установка Upper и Lower.
            var dialPart = entMan.GetComponent<ClockworkPartComponent>(dialUid);
            Assert.That(heartSys.TryCompleteInstallPart((heartUid, heartComp), (dialUid, dialPart), cultist), Is.True);
            Assert.That(heartComp.CurseDial, Is.False);
            Assert.That(heartComp.TotalCurses, Is.EqualTo(2));

            // Устанавливаем Upper и Lower -> стадия NeedsSummoning, но Ковчег ещё НЕ заспавнен!
            Assert.That(heartSys.TryCompleteInstallPart((heartUid, heartComp), (upperUid, upperPart), cultist), Is.True);
            var lowerPart = entMan.GetComponent<ClockworkPartComponent>(lowerUid);
            Assert.That(heartSys.TryCompleteInstallPart((heartUid, heartComp), (lowerUid, lowerPart), cultist), Is.True);

            Assert.That(heartComp.TotalCurses, Is.EqualTo(0));
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedsSummoning));
            Assert.That(entMan.EntityQuery<ArkOfClockworkJusticarComponent>().Any(), Is.False);

            // Попытка запуска Ковчега Осколком при 0 энергии -> отказ.
            var shard = entMan.SpawnEntity(ShardProtoId, coords);
            Assert.That(heartSys.CanActivateArkWithShard((heartUid, heartComp), shard, cultist, quiet: true), Is.False);

            // Выдаём 250 энергии и активируем Ковчег Осколком.
            rule.ClockworkPower = 250;
            Assert.That(heartSys.TryActivateArkWithShard((heartUid, heartComp), shard, cultist), Is.True);
            Assert.That(rule.ClockworkPower, Is.EqualTo(0));
            Assert.That(entMan.EntityQuery<ArkOfClockworkJusticarComponent>().Any(), Is.True);
            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 4: Чары Сердца (Stun-пульс), реальное наложение StatusEffectMuted через StatusEffectNew,
    /// иммунитет культиста и священника, а также перегрев и остывание на следующем обычном пульсе.
    /// </summary>
    [Test]
    public async Task HeartEnchantStunPulseStatusEffectNewAndOverheatTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ItemEnchantSystem>();
        var statusSys = server.System<StatusEffectsSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid ruleEnt = default;
        EntityUid heartUid = default;
        EntityUid enemy = default;
        EntityUid chaplain = default;
        EntityUid cultist = default;

        await server.WaitAssertion(() =>
        {
            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            var rule = entMan.GetComponent<ClockworkCultRuleComponent>(ruleEnt);

            cultist = entMan.SpawnEntity("MobHuman", coords);
            enemy = entMan.SpawnEntity("MobHuman", coords);
            chaplain = entMan.SpawnEntity("MobHuman", coords);
            entMan.EnsureComponent<BibleUserComponent>(chaplain);

            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            heartUid = entMan.SpawnEntity(HeartProtoId, coords);
            var heartComp = entMan.GetComponent<HeartOfRatvarComponent>(heartUid);
            heartComp.CurseDial = false;
            heartComp.PulseInterval = TimeSpan.FromSeconds(1);
            heartComp.NextPulse = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime + TimeSpan.FromSeconds(0.5);

            // Зачаровываем Сердце на Stun-пульс.
            Assert.That(enchantSys.TryApplyEnchant(heartUid, heartComp.StunEnchantId, cultist), Is.True);
        });

        // Ждём срабатывания зачарованного Stun-пульса (на 0.5с; следующий обычный пульс будет на 1.5с).
        await pair.RunSeconds(0.7f);

        await server.WaitAssertion(() =>
        {
            var heartComp = entMan.GetComponent<HeartOfRatvarComponent>(heartUid);

            // Враг получил StatusEffectMuted через StatusEffectNew; культист и священник — нет.
            Assert.That(statusSys.TryEffectsWithComp<MutedStatusEffectComponent>(enemy, out _), Is.True);
            Assert.That(statusSys.TryEffectsWithComp<MutedStatusEffectComponent>(cultist, out _), Is.False);
            Assert.That(statusSys.TryEffectsWithComp<MutedStatusEffectComponent>(chaplain, out _), Is.False);

            // Чара снята, Сердце перегрето.
            Assert.That(entMan.HasComponent<ActiveItemEnchantComponent>(heartUid), Is.False);
            Assert.That(heartComp.Overheated, Is.True);
        });

        // Ждём следующий обычный пульс -> перегрев сбрасывается.
        await pair.RunSeconds(1.2f);

        await server.WaitAssertion(() =>
        {
            var heartComp = entMan.GetComponent<HeartOfRatvarComponent>(heartUid);
            Assert.That(heartComp.Overheated, Is.False);
            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 5: Маяк конвертирует тайл (0, 0) под собой; тройной шлюз заменяется 3 латунными шлюзами,
    /// направленное окно не трогается, обычное окно конвертируется; Алтарь не пристёгивает при спаме;
    /// Циферблат перетаскивается стандартным PullingSystem; компас синхронизирует PinpointerVisuals.IsActive.
    /// </summary>
    [Test]
    public async Task Slice5PolishMechanicsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var beaconSys = server.System<HeraldsBeaconSystem>();
        var worldConv = server.System<WorldConversionSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefMan = server.ResolveDependency<Robust.Shared.Map.ITileDefinitionManager>();
        var pullingSys = server.System<PullingSystem>();
        var appearanceSys = server.System<SharedAppearanceSystem>();
        var buckleSys = server.System<BuckleSystem>();
        var handsSys = server.System<SharedHandsSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        await server.WaitAssertion(() =>
        {
            var ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            var rule = entMan.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
            rule.Stage = ClockworkCultStage.NeedHeart;
            rule.RitualZones.Clear();

            var cultist = entMan.SpawnEntity("MobHuman", coords);
            var nonCultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0, 1)));
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            // 1. Маяк обязательно конвертирует тайл под собой (0, 0) первым.
            var beaconCoords = coords.Offset(new Vector2(5, 0));
            var centerTile = mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp, beaconCoords);
            mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, centerTile, new Tile(1));
            Assert.That(beaconSys.TryConvertNeighborFloor(beaconCoords, "FloorBrass", 5), Is.True);
            var afterTile = mapSys.GetTileRef(map.Grid.Owner, map.Grid.Comp, centerTile);
            var afterDef = (ContentTileDefinition)tileDefMan[afterTile.Tile.TypeId];
            Assert.That(afterDef.ID, Is.EqualTo("FloorBrass"));

            // 2. Тройной шлюз -> 3 латунных шлюза; обычное окно -> латунное; направленное окно -> не тронуто.
            var convCenter = coords.Offset(new Vector2(15, 0));
            EnsureFloor3x3(mapSys, map.Grid, convCenter);
            var tripleAirlock = entMan.SpawnEntity("TripleGlassAirlock", convCenter);
            var fullWindow = entMan.SpawnEntity("Window", convCenter.Offset(new Vector2(0, 2)));
            var dirWindow = entMan.SpawnEntity("WindowDirectional", convCenter.Offset(new Vector2(0, -2)));
            worldConv.ConvertArea(convCenter, 3f, "ClockworkWorldConversion");

            Assert.That(entMan.IsQueuedForDeletion(tripleAirlock), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(fullWindow), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(dirWindow), Is.False);

            var airlockCount = 0;
            var clockWindowCount = 0;
            var metaQuery = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (metaQuery.MoveNext(out _, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID == "PinionAirlockGlass" &&
                    xform.Anchored &&
                    (xform.Coordinates.Position - convCenter.Position).Length() <= 2f)
                {
                    airlockCount++;
                }
                else if (meta.EntityPrototype?.ID == "WindowClockwork")
                {
                    clockWindowCount++;
                }
            }

            Assert.That(airlockCount, Is.EqualTo(3));
            Assert.That(clockWindowCount, Is.EqualTo(1));

            // 3. Пустая рука и обычный предмет не призывают Сердце на Алтаре; только Странный осколок + отмена подтверждения.
            var altarCoords = coords.Offset(new Vector2(-5, 0));
            EnsureFloor3x3(mapSys, map.Grid, altarCoords);
            var xformSys = server.System<SharedTransformSystem>();
            xformSys.SetCoordinates(cultist, altarCoords);
            var altarUid = entMan.SpawnEntity(AltarProtoId, altarCoords);
            var altarXform = entMan.GetComponent<TransformComponent>(altarUid);
            if (!altarXform.Anchored)
                xformSys.AnchorEntity((altarUid, altarXform));
            var altarComp = entMan.GetComponent<ClockworkAltarComponent>(altarUid);
            var handEv = new InteractHandEvent(cultist, altarUid);
            entMan.EventBus.RaiseLocalEvent(altarUid, handEv, true);
            Assert.That(rule.ActiveHeart, Is.Null);
            buckleSys.Unbuckle((cultist, null), cultist);

            var dummyItem = entMan.SpawnEntity("SheetBrass1", altarCoords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, dummyItem), Is.True);
            Assert.That(heartSys.CanSummonHeartOnAltar((altarUid, altarComp), dummyItem, cultist, quiet: true), Is.False);

            var testShard = entMan.SpawnEntity(ShardProtoId, altarCoords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, testShard), Is.True);
            Assert.That(heartSys.CanSummonHeartOnAltar((altarUid, altarComp), testShard, cultist, quiet: true), Is.True);
            heartSys.OnSummonHeartCancelled(altarUid, cultist, showPopup: false);
            Assert.That(heartSys.HasOpenConfirmDialog(altarUid), Is.False);
            Assert.That(entMan.IsQueuedForDeletion(testShard), Is.False);
            Assert.That(entMan.IsQueuedForDeletion(altarUid), Is.False);

            // 4. Циферблат перетаскивается стандартным PullingSystem (культист -> true, не-культист -> false).
            handsSys.TryDrop(cultist, dummyItem);
            xformSys.SetCoordinates(cultist, coords);
            var dialUid = entMan.SpawnEntity("SunriseClockworkSealDial", coords.Offset(new Vector2(1, 0)));
            Assert.That(pullingSys.TryStartPull(nonCultist, dialUid), Is.False);
            Assert.That(pullingSys.TryStartPull(cultist, dialUid), Is.True);
            pullingSys.TryStopPull(dialUid, entMan.GetComponent<Content.Shared.Movement.Pulling.Components.PullableComponent>(dialUid), cultist);

            // Старт DoAfter установки детали не запускает тиканье Сердца; переход в Ковчег останавливает потоки Сердца.
            var testHeartUid = entMan.SpawnEntity(HeartProtoId, coords.Offset(new Vector2(0, 3)));
            var testHeartComp = entMan.GetComponent<HeartOfRatvarComponent>(testHeartUid);
            var dialPart = entMan.GetComponent<ClockworkPartComponent>(dialUid);
            Assert.That(heartSys.TryStartInstallPart((testHeartUid, testHeartComp), (dialUid, dialPart), cultist), Is.True);
            Assert.That(testHeartComp.TickAudioStream, Is.Null);

            testHeartComp.TickAudioStream = entMan.SpawnEntity(null, coords);
            testHeartComp.PulseAudioStream = entMan.SpawnEntity(null, coords);
            heartSys.TransformHeartToArk((testHeartUid, testHeartComp, entMan.GetComponent<TransformComponent>(testHeartUid)));
            Assert.That(testHeartComp.TickAudioStream, Is.Null);
            Assert.That(testHeartComp.PulseAudioStream, Is.Null);

            // 5. Заводной компас синхронизирует PinpointerVisuals.IsActive в AppearanceComponent.
            var pinUid = entMan.SpawnEntity("SunriseClockworkPinpointer", coords);
            var clockPin = entMan.GetComponent<ClockworkPinpointerComponent>(pinUid);
            Assert.That(heartSys.TryCyclePinpointerMode((pinUid, clockPin), cultist), Is.True);
            Assert.That(appearanceSys.TryGetData<bool>(pinUid, PinpointerVisuals.IsActive, out var isActive) && isActive, Is.True);

            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 6: Проверяет фиксы ревью Среза 5:
    /// 1) Dial после возврата из космоса остаётся динамическим и тянется PullingSystem;
    /// 2) ConfirmSummonHeartEui и CanSummonHeartOnAltar отклоняют подтверждение при отходе, отсутствии осколка в руке,
    ///    смерти, выходе из тела и откреплении Алтаря;
    /// 3) Призывающий культист и не-культист выталкиваются из 3×3 зоны Сердца при его появлении.
    /// </summary>
    [Test]
    public async Task Slice5ReviewFixesVerificationTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var pullingSys = server.System<PullingSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var physSys = server.System<SharedPhysicsSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var mobStateSys = server.System<MobStateSystem>();
        var playerMan = server.ResolveDependency<Robust.Server.Player.IPlayerManager>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        await server.WaitAssertion(() =>
        {
            EnsureFloor3x3(mapSys, map.Grid, coords);
            var ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            var rule = entMan.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
            rule.Stage = ClockworkCultStage.NeedHeart;
            rule.RitualZones.Clear();

            var cultist = entMan.SpawnEntity("MobHuman", coords);
            var nonCultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0.5f, 0)));
            var otherBody = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(4, 0)));
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            // 1. Dial после возврата из космоса остаётся Dynamic, незакреплённым, с нулевой скоростью и тянется PullingSystem.
            var tempHeart = entMan.SpawnEntity(HeartProtoId, coords.Offset(new Vector2(0, 1)));
            var tempWarp = entMan.SpawnEntity("WarpPoint", coords.Offset(new Vector2(0, -1)));
            entMan.GetComponent<Content.Shared.Warps.WarpPointComponent>(tempWarp).Location = "TestReturn";
            var dialUid = entMan.SpawnEntity("SunriseClockworkSealDial", coords.Offset(new Vector2(3, 0)));
            var dialPhys = entMan.GetComponent<PhysicsComponent>(dialUid);
            physSys.SetLinearVelocity(dialUid, new Vector2(5f, -3f), body: dialPhys);
            physSys.SetAngularVelocity(dialUid, 4f, body: dialPhys);
            xformSys.SetMapCoordinates(dialUid, new MapCoordinates(new Vector2(500, 500), map.MapId));
            heartSys.CheckPartsStationBounds();

            var dialXform = entMan.GetComponent<TransformComponent>(dialUid);
            Assert.That(dialXform.GridUid, Is.EqualTo(map.Grid.Owner));
            Assert.That(dialXform.Anchored, Is.False);
            Assert.That(dialPhys.BodyType, Is.EqualTo(BodyType.Dynamic));
            Assert.That(dialPhys.LinearVelocity, Is.EqualTo(Vector2.Zero));
            Assert.That(dialPhys.AngularVelocity, Is.EqualTo(0f));
            xformSys.SetCoordinates(cultist, dialXform.Coordinates);
            Assert.That(pullingSys.TryStartPull(cultist, dialUid), Is.True);
            pullingSys.TryStopPull(dialUid, entMan.GetComponent<Content.Shared.Movement.Pulling.Components.PullableComponent>(dialUid), cultist);
            entMan.DeleteEntity(dialUid);
            entMan.DeleteEntity(tempHeart);
            entMan.DeleteEntity(tempWarp);
            xformSys.SetCoordinates(cultist, coords);

            // 2. Безопасность ConfirmSummonHeartEui и CanSummonHeartOnAltar.
            var altarUid = entMan.SpawnEntity(AltarProtoId, coords);
            var altarComp = entMan.GetComponent<ClockworkAltarComponent>(altarUid);
            var altarXform = entMan.GetComponent<TransformComponent>(altarUid);
            if (!altarXform.Anchored)
                xformSys.AnchorEntity((altarUid, altarXform));

            var shardUid = entMan.SpawnEntity(ShardProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, shardUid), Is.True);

            var session = pair.Player!;
            Assert.That(session, Is.Not.Null);
            Assert.That(playerMan.SetAttachedEntity(session, cultist), Is.True);

            // (a) Игрок отошёл дальше 2.5 тайлов -> EUI отклоняет подтверждение и освобождает Алтарь.
            Assert.That(heartSys.TryRequestSummonHeartOnAltar((altarUid, altarComp), shardUid, cultist), Is.True);
            Assert.That(heartSys.HasOpenConfirmDialog(altarUid), Is.True);
            var euiMoved = heartSys.GetOpenConfirmDialog(altarUid)!;
            xformSys.SetCoordinates(cultist, coords.Offset(new Vector2(4, 0)));
            euiMoved.HandleMessage(new Content.Shared._Sunrise.ClockworkCult.UI.ConfirmSummonHeartChoiceMessage(
                Content.Shared._Sunrise.ClockworkCult.UI.ConfirmSummonHeartUiButton.Confirm));
            Assert.That(heartSys.HasOpenConfirmDialog(altarUid), Is.False);
            Assert.That(rule.ActiveHeart, Is.Null);
            xformSys.SetCoordinates(cultist, coords);

            // (b) Осколок не в руке (выброшен) -> отказ.
            handsSys.TryDrop(cultist, shardUid);
            Assert.That(heartSys.CanSummonHeartOnAltar((altarUid, altarComp), shardUid, cultist, quiet: true), Is.False);
            Assert.That(handsSys.TryPickupAnyHand(cultist, shardUid), Is.True);

            // (c) Игрок мёртв -> отказ.
            mobStateSys.ChangeMobState(cultist, MobState.Dead);
            Assert.That(heartSys.CanSummonHeartOnAltar((altarUid, altarComp), shardUid, cultist, quiet: true), Is.False);
            mobStateSys.ChangeMobState(cultist, MobState.Alive);
            if (!handsSys.IsHolding(cultist, shardUid))
                Assert.That(handsSys.TryPickupAnyHand(cultist, shardUid), Is.True);

            // (d) Игрок вышел из тела (AttachedEntity != _userUid) -> EUI отклоняет подтверждение.
            Assert.That(heartSys.TryRequestSummonHeartOnAltar((altarUid, altarComp), shardUid, cultist), Is.True);
            var euiDetached = heartSys.GetOpenConfirmDialog(altarUid)!;
            Assert.That(playerMan.SetAttachedEntity(session, otherBody), Is.True);
            euiDetached.HandleMessage(new Content.Shared._Sunrise.ClockworkCult.UI.ConfirmSummonHeartChoiceMessage(
                Content.Shared._Sunrise.ClockworkCult.UI.ConfirmSummonHeartUiButton.Confirm));
            Assert.That(heartSys.HasOpenConfirmDialog(altarUid), Is.False);
            Assert.That(rule.ActiveHeart, Is.Null);
            Assert.That(playerMan.SetAttachedEntity(session, cultist), Is.True);

            // (e) Открепление Алтаря принудительно закрывает активный диалог.
            Assert.That(heartSys.TryRequestSummonHeartOnAltar((altarUid, altarComp), shardUid, cultist), Is.True);
            Assert.That(heartSys.HasOpenConfirmDialog(altarUid), Is.True);
            xformSys.Unanchor(altarUid, altarXform);
            Assert.That(heartSys.HasOpenConfirmDialog(altarUid), Is.False);
            xformSys.AnchorEntity((altarUid, altarXform));

            // 3. При спавне Сердца культист и не-культист выталкиваются из 3×3 коллайдера; не-культист получает knockdown.
            xformSys.SetCoordinates(cultist, coords);
            xformSys.SetCoordinates(nonCultist, coords.Offset(new Vector2(0.5f, 0)));
            Assert.That(heartSys.TryCompleteSummonHeartWithShard(altarUid, shardUid, cultist), Is.True);
            Assert.That(rule.ActiveHeart, Is.Not.Null);

            var cultistDelta = entMan.GetComponent<TransformComponent>(cultist).Coordinates.Position - coords.Position;
            var nonCultistDelta = entMan.GetComponent<TransformComponent>(nonCultist).Coordinates.Position - coords.Position;
            Assert.That(MathF.Max(MathF.Abs(cultistDelta.X), MathF.Abs(cultistDelta.Y)), Is.GreaterThanOrEqualTo(1.5f));
            Assert.That(MathF.Max(MathF.Abs(nonCultistDelta.X), MathF.Abs(nonCultistDelta.Y)), Is.GreaterThanOrEqualTo(1.5f));
            var standingSys = server.System<Content.Shared.Standing.StandingStateSystem>();
            Assert.That(standingSys.IsDown(nonCultist), Is.True);
            Assert.That(standingSys.IsDown(cultist), Is.False);

            playerMan.SetAttachedEntity(session, null);
            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }
}
