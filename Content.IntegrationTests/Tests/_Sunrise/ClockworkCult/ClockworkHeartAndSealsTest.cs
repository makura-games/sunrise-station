using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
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

    [TestCase(false)]
    [TestCase(true)]
    public async Task HeartPulseUsesConfiguredEmpEnergyAndDuration(bool enchanted)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid cell = default;
        EntityUid headset = default;
        await server.WaitPost(() =>
        {
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false), Is.True);
            var enemy = em.SpawnEntity("MobHuman", map.GridCoords);
            var chaplain = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<BibleUserComponent>(chaplain);
            headset = em.SpawnEntity("ClothingHeadsetService", map.GridCoords);
            var protectedHeadset = em.SpawnEntity("ClothingHeadsetService", map.GridCoords);
            var inventory = server.System<Content.Shared.Inventory.InventorySystem>();
            Assert.That(inventory.TryEquip(enemy, headset, "ears", force: true), Is.True);
            Assert.That(inventory.TryEquip(chaplain, protectedHeadset, "ears", force: true), Is.True);
            cell = em.SpawnEntity("PowerCellHigh", map.GridCoords);
            var protectedCell = em.SpawnEntity("PowerCellHigh", map.GridCoords);
            var hands = server.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(enemy, cell), Is.True);
            Assert.That(hands.TryPickupAnyHand(chaplain, protectedCell), Is.True);
            var battery = server.System<Content.Server.Power.EntitySystems.BatterySystem>();
            var before = battery.GetCharge(cell).Charge;
            var protectedBefore = battery.GetCharge(protectedCell).Charge;
            Assert.That(before, Is.GreaterThan(1000));
            var heartUid = em.SpawnEntity(HeartProtoId, map.GridCoords);
            var heart = em.GetComponent<HeartOfRatvarComponent>(heartUid);
            heart.CurseDial = false;
            heart.PulseInterval = TimeSpan.FromMinutes(1);
            heart.NextPulse = TimeSpan.Zero;
            heart.EmpEnergy = heart.HumanoidEmpEnergy = 1000f;
            heart.EmpDuration = heart.HumanoidEmpDuration = TimeSpan.FromSeconds(2);
            heart.HumanoidParalyzeDuration = TimeSpan.FromSeconds(2);
            if (enchanted)
                Assert.That(server.System<ClockworkItemEnchantSystem>().TryApplyEnchant(heartUid, heart.EmpEnchantId, user), Is.True);
            server.System<HeartOfRatvarSystem>().Update(0);
            Assert.That(battery.GetCharge(cell).Charge, Is.EqualTo(before - 1000).Within(0.01f));
            Assert.That(battery.GetCharge(protectedCell).Charge, Is.EqualTo(protectedBefore));
            var until = em.GetComponent<Content.Shared.Emp.EmpDisabledComponent>(headset).DisabledUntil;
            Assert.That(until - server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime, Is.EqualTo(TimeSpan.FromSeconds(2)));
            Assert.That(em.HasComponent<Content.Shared.Emp.EmpDisabledComponent>(protectedHeadset), Is.False);
        });
        await pair.RunSeconds(2.3f);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<Content.Shared.Emp.EmpDisabledComponent>(headset), Is.False));
        await pair.CleanReturnAsync();
    }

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
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.SummoningArk));
            Assert.That(rule.ActiveArk, Is.Not.Null);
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
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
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

            // 1. Маяк обязательно конвертирует тайл под собой (0, 0) первым и спавнит визуальный эффект конвертации пола.
            var beaconCoords = coords.Offset(new Vector2(5, 0));
            var centerTile = mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp, beaconCoords);
            mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, centerTile, new Tile(1));
            Assert.That(beaconSys.TryConvertNeighborFloor(beaconCoords, "FloorBrass", 5), Is.True);
            var afterTile = mapSys.GetTileRef(map.Grid.Owner, map.Grid.Comp, centerTile);
            var afterDef = (ContentTileDefinition)tileDefMan[afterTile.Tile.TypeId];
            Assert.That(afterDef.ID, Is.EqualTo("FloorBrass"));

            var floorEffectsAfterFirst = 0;
            var effectQuery = entMan.EntityQueryEnumerator<MetaDataComponent, Robust.Shared.Spawners.TimedDespawnComponent>();
            while (effectQuery.MoveNext(out _, out var effectMeta, out _))
            {
                if (effectMeta.EntityPrototype?.ID == "SunriseClockworkFloorConvertEffect")
                    floorEffectsAfterFirst++;
            }

            Assert.That(floorEffectsAfterFirst, Is.EqualTo(1));

            // Повторный вызов по уже латунному тайлу (radius = 0) возвращает false и не спавнит лишних эффектов.
            Assert.That(beaconSys.TryConvertNeighborFloor(beaconCoords, "FloorBrass", 0), Is.False);
            var floorEffectsAfterSecond = 0;
            var effectQuery2 = entMan.EntityQueryEnumerator<MetaDataComponent>();
            while (effectQuery2.MoveNext(out _, out var effectMeta))
            {
                if (effectMeta.EntityPrototype?.ID == "SunriseClockworkFloorConvertEffect")
                    floorEffectsAfterSecond++;
            }

            Assert.That(floorEffectsAfterSecond, Is.EqualTo(floorEffectsAfterFirst));

            // 2. Тройной шлюз -> 3 латунных шлюза; обычное окно -> латунное; направленное окно -> направленное латунное.
            var convCenter = coords.Offset(new Vector2(15, 0));
            EnsureFloor3x3(mapSys, map.Grid, convCenter);
            var tripleAirlock = entMan.SpawnEntity("TripleGlassAirlock", convCenter);
            var fullWindow = entMan.SpawnEntity("Window", convCenter.Offset(new Vector2(0, 2)));
            var dirWindow = entMan.SpawnEntity("WindowDirectional", convCenter.Offset(new Vector2(0, -2)));
            worldConv.ConvertArea(convCenter, 3f, "ClockworkWorldConversion");

            Assert.That(entMan.IsQueuedForDeletion(tripleAirlock), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(fullWindow), Is.True);
            Assert.That(entMan.IsQueuedForDeletion(dirWindow), Is.True);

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
            rule.Stage = ClockworkCultStage.BreakSeals;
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
    public async Task HeartConfirmationRechecksConditionsAndPartsReturnToStationTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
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

        var originalAttachedEntity = await ClockworkTestSetup.Post(server, () => pair.Player!.AttachedEntity);
        try
        {
            await server.WaitPost(() =>
            {
                EnsureFloor3x3(mapSys, map.Grid, coords);
            });
            var ruleEnt = await ClockworkTestSetup.Post(server, () => ticker.AddGameRule(ClockworkGameRuleProtoId));
            await server.WaitPost(() =>
            {
                ticker.StartGameRule(ruleEnt);
            });
            var rule = await ClockworkTestSetup.Post(server, () => entMan.GetComponent<ClockworkCultRuleComponent>(ruleEnt));
            await server.WaitPost(() =>
            {
                rule.Stage = ClockworkCultStage.NeedHeart;
                rule.RitualZones.Clear();
            });
            var cultist = await ClockworkTestSetup.Post(server, () => entMan.SpawnEntity("MobHuman", coords));
            var nonCultist = await ClockworkTestSetup.Post(server, () => entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0.5f, 0))));
            var otherBody = await ClockworkTestSetup.Post(server, () => entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(4, 0))));
            await ClockworkTestSetup.AssertPost(server, () => cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);
            // 1. Dial после возврата из космоса остаётся Dynamic, незакреплённым, с нулевой скоростью и тянется PullingSystem.
            var tempHeart = await ClockworkTestSetup.Post(server, () => entMan.SpawnEntity(HeartProtoId, coords.Offset(new Vector2(0, 1))));
            var tempWarp = await ClockworkTestSetup.Post(server, () => entMan.SpawnEntity("WarpPoint", coords.Offset(new Vector2(0, -1))));
            await server.WaitPost(() =>
            {
                entMan.GetComponent<Content.Shared.Warps.WarpPointComponent>(tempWarp).Location = "TestReturn";
            });
            var dialUid = await ClockworkTestSetup.Post(server, () => entMan.SpawnEntity("SunriseClockworkSealDial", coords.Offset(new Vector2(3, 0))));
            var dialPhys = await ClockworkTestSetup.Post(server, () => entMan.GetComponent<PhysicsComponent>(dialUid));
            await server.WaitPost(() =>
            {
                physSys.SetLinearVelocity(dialUid, new Vector2(5f, -3f), body: dialPhys);
                physSys.SetAngularVelocity(dialUid, 4f, body: dialPhys);
                xformSys.SetMapCoordinates(dialUid, new MapCoordinates(new Vector2(500, 500), map.MapId));
                heartSys.CheckPartsStationBounds();
            });
            var dialXform = await ClockworkTestSetup.Post(server, () => entMan.GetComponent<TransformComponent>(dialUid));
            await ClockworkTestSetup.AssertPost(server, () => dialXform.GridUid, Is.EqualTo(map.Grid.Owner));
            await ClockworkTestSetup.AssertPost(server, () => dialXform.Anchored, Is.False);
            await ClockworkTestSetup.AssertPost(server, () => dialPhys.BodyType, Is.EqualTo(BodyType.Dynamic));
            await ClockworkTestSetup.AssertPost(server, () => dialPhys.LinearVelocity, Is.EqualTo(Vector2.Zero));
            await ClockworkTestSetup.AssertPost(server, () => dialPhys.AngularVelocity, Is.EqualTo(0f));
            await server.WaitPost(() =>
            {
                xformSys.SetCoordinates(cultist, dialXform.Coordinates);
            });
            await ClockworkTestSetup.AssertPost(server, () => pullingSys.TryStartPull(cultist, dialUid), Is.True);
            await server.WaitPost(() =>
            {
                pullingSys.TryStopPull(dialUid, entMan.GetComponent<Content.Shared.Movement.Pulling.Components.PullableComponent>(dialUid), cultist);
                entMan.DeleteEntity(dialUid);
                entMan.DeleteEntity(tempHeart);
                entMan.DeleteEntity(tempWarp);
                xformSys.SetCoordinates(cultist, coords);
            });
            // 2. Безопасность ConfirmSummonHeartEui и CanSummonHeartOnAltar.
            var altarUid = await ClockworkTestSetup.Post(server, () => entMan.SpawnEntity(AltarProtoId, coords));
            var altarComp = await ClockworkTestSetup.Post(server, () => entMan.GetComponent<ClockworkAltarComponent>(altarUid));
            var altarXform = await ClockworkTestSetup.Post(server, () => entMan.GetComponent<TransformComponent>(altarUid));
            if (await ClockworkTestSetup.Post(server, () => !altarXform.Anchored))
            {
                await server.WaitPost(() =>
                {
                    xformSys.AnchorEntity((altarUid, altarXform));
                });
            }
            var shardUid = await ClockworkTestSetup.Post(server, () => entMan.SpawnEntity(ShardProtoId, coords));
            await ClockworkTestSetup.AssertPost(server, () => handsSys.TryPickupAnyHand(cultist, shardUid), Is.True);
            var session = await ClockworkTestSetup.Post(server, () => pair.Player!);
            await ClockworkTestSetup.AssertPost(server, () => session, Is.Not.Null);
            await ClockworkTestSetup.AssertPost(server, () => playerMan.SetAttachedEntity(session, cultist), Is.True);
            // (a) Игрок отошёл дальше 2.5 тайлов -> EUI отклоняет подтверждение и освобождает Алтарь.
            await ClockworkTestSetup.AssertPost(server, () => heartSys.TryRequestSummonHeartOnAltar((altarUid, altarComp), shardUid, cultist), Is.True);
            await ClockworkTestSetup.AssertPost(server, () => heartSys.HasOpenConfirmDialog(altarUid), Is.True);
            var euiMoved = await ClockworkTestSetup.Post(server, () => heartSys.GetOpenConfirmDialog(altarUid)!);
            await server.WaitPost(() =>
            {
                xformSys.SetCoordinates(cultist, coords.Offset(new Vector2(4, 0)));
                euiMoved.HandleMessage(new Content.Shared._Sunrise.ClockworkCult.UI.ConfirmSummonHeartChoiceMessage(
                Content.Shared._Sunrise.ClockworkCult.UI.ConfirmSummonHeartUiButton.Confirm));
            });
            await ClockworkTestSetup.AssertPost(server, () => heartSys.HasOpenConfirmDialog(altarUid), Is.False);
            await ClockworkTestSetup.AssertPost(server, () => rule.ActiveHeart, Is.Null);
            await server.WaitPost(() =>
            {
                xformSys.SetCoordinates(cultist, coords);
            });
            // (b) Осколок не в руке (выброшен) -> отказ.
            await server.WaitPost(() =>
            {
                handsSys.TryDrop(cultist, shardUid);
            });
            await ClockworkTestSetup.AssertPost(server, () => heartSys.CanSummonHeartOnAltar((altarUid, altarComp), shardUid, cultist, quiet: true), Is.False);
            await ClockworkTestSetup.AssertPost(server, () => handsSys.TryPickupAnyHand(cultist, shardUid), Is.True);
            // (c) Игрок мёртв -> отказ.
            await server.WaitPost(() =>
            {
                mobStateSys.ChangeMobState(cultist, MobState.Dead);
            });
            await ClockworkTestSetup.AssertPost(server, () => heartSys.CanSummonHeartOnAltar((altarUid, altarComp), shardUid, cultist, quiet: true), Is.False);
            await server.WaitPost(() =>
            {
                mobStateSys.ChangeMobState(cultist, MobState.Alive);
            });
            if (await ClockworkTestSetup.Post(server, () => !handsSys.IsHolding(cultist, shardUid)))
            {
                await ClockworkTestSetup.AssertPost(server, () => handsSys.TryPickupAnyHand(cultist, shardUid), Is.True);
            }
            // (d) Игрок вышел из тела (AttachedEntity != _userUid) -> EUI отклоняет подтверждение.
            await ClockworkTestSetup.AssertPost(server, () => heartSys.TryRequestSummonHeartOnAltar((altarUid, altarComp), shardUid, cultist), Is.True);
            var euiDetached = await ClockworkTestSetup.Post(server, () => heartSys.GetOpenConfirmDialog(altarUid)!);
            await ClockworkTestSetup.AssertPost(server, () => playerMan.SetAttachedEntity(session, otherBody), Is.True);
            await server.WaitPost(() =>
            {
                euiDetached.HandleMessage(new Content.Shared._Sunrise.ClockworkCult.UI.ConfirmSummonHeartChoiceMessage(
                Content.Shared._Sunrise.ClockworkCult.UI.ConfirmSummonHeartUiButton.Confirm));
            });
            await ClockworkTestSetup.AssertPost(server, () => heartSys.HasOpenConfirmDialog(altarUid), Is.False);
            await ClockworkTestSetup.AssertPost(server, () => rule.ActiveHeart, Is.Null);
            await ClockworkTestSetup.AssertPost(server, () => playerMan.SetAttachedEntity(session, cultist), Is.True);
            // (e) Открепление Алтаря принудительно закрывает активный диалог.
            await ClockworkTestSetup.AssertPost(server, () => heartSys.TryRequestSummonHeartOnAltar((altarUid, altarComp), shardUid, cultist), Is.True);
            await ClockworkTestSetup.AssertPost(server, () => heartSys.HasOpenConfirmDialog(altarUid), Is.True);
            await server.WaitPost(() =>
            {
                xformSys.Unanchor(altarUid, altarXform);
            });
            await ClockworkTestSetup.AssertPost(server, () => heartSys.HasOpenConfirmDialog(altarUid), Is.False);
            await server.WaitPost(() =>
            {
                xformSys.AnchorEntity((altarUid, altarXform));
            });
            // 3. При спавне Сердца культист и не-культист выталкиваются из 3×3 коллайдера; не-культист получает knockdown.
            await server.WaitPost(() =>
            {
                xformSys.SetCoordinates(cultist, coords);
                xformSys.SetCoordinates(nonCultist, coords.Offset(new Vector2(0.5f, 0)));
            });
            await ClockworkTestSetup.AssertPost(server, () => heartSys.TryCompleteSummonHeartWithShard(altarUid, shardUid, cultist), Is.True);
            await ClockworkTestSetup.AssertPost(server, () => rule.ActiveHeart, Is.Not.Null);
            var cultistDelta = await ClockworkTestSetup.Post(server, () => entMan.GetComponent<TransformComponent>(cultist).Coordinates.Position - coords.Position);
            var nonCultistDelta = await ClockworkTestSetup.Post(server, () => entMan.GetComponent<TransformComponent>(nonCultist).Coordinates.Position - coords.Position);
            await ClockworkTestSetup.AssertPost(server, () => MathF.Max(MathF.Abs(cultistDelta.X), MathF.Abs(cultistDelta.Y)), Is.GreaterThanOrEqualTo(1.5f));
            await ClockworkTestSetup.AssertPost(server, () => MathF.Max(MathF.Abs(nonCultistDelta.X), MathF.Abs(nonCultistDelta.Y)), Is.GreaterThanOrEqualTo(1.5f));
            var standingSys = await ClockworkTestSetup.Post(server, () => server.System<Content.Shared.Standing.StandingStateSystem>());
            await ClockworkTestSetup.AssertPost(server, () => standingSys.IsDown(nonCultist), Is.True);
            await ClockworkTestSetup.AssertPost(server, () => standingSys.IsDown(cultist), Is.False);
            await server.WaitPost(() =>
            {
                playerMan.SetAttachedEntity(session, null);
                entMan.DeleteEntity(ruleEnt);
            });

        }
        finally
        {
            await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!,
                originalAttachedEntity is { } original && entMan.EntityExists(original) ? original : null));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RitualZonesAndAltarExcludeSpaceLatticeBeacons()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var ruleSys = server.System<ClockworkCultRuleSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefMan = server.ResolveDependency<Robust.Shared.Map.ITileDefinitionManager>();

        var map = await pair.CreateTestMap();
        var interiorCoords = map.GridCoords;
        var latticeCoords = map.GridCoords.Offset(new Vector2(20, 0));

        await server.WaitAssertion(() =>
        {
            EnsureFloor3x3(mapSys, map.Grid, interiorCoords);

            // Создаём отдельную площадку 3×3 из решёток (isSpace: true) с маяком «Соляры».
            var latticeDef = (Content.Shared.Maps.ContentTileDefinition)tileDefMan["Lattice"];
            var latticeCenter = mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp, latticeCoords);
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, latticeCenter + new Vector2i(dx, dy), new Tile(latticeDef.TileId));
                }
            }

            var stationEnt = entMan.SpawnEntity(null, interiorCoords);
            var stationData = entMan.EnsureComponent<Content.Shared.Station.Components.StationDataComponent>(stationEnt);
            server.System<Content.Server.Station.Systems.StationSystem>()
                .AddGridToStation(stationEnt, map.Grid.Owner, map.Grid.Comp, stationData);

            var interiorWarp = entMan.SpawnEntity("WarpPoint", interiorCoords);
            entMan.GetComponent<Content.Shared.Warps.WarpPointComponent>(interiorWarp).Location = "Инженерка";

            var latticeWarp = entMan.SpawnEntity("WarpPoint", latticeCoords);
            entMan.GetComponent<Content.Shared.Warps.WarpPointComponent>(latticeWarp).Location = "Соляры";

            var ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            var rule = entMan.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
            rule.RitualZones.Clear();
            ruleSys.RecalculateGoals(rule);

            Assert.That(rule.RitualZones.Any(z => z.Name == "Инженерка"), Is.True);
            Assert.That(rule.RitualZones.Any(z => z.Name == "Соляры"), Is.False);

            // Даже при пустом списке зон Алтарь на решётках в космосе не допускает призыв Сердца.
            rule.Stage = ClockworkCultStage.NeedHeart;
            rule.RitualZones.Clear();

            var cultist = entMan.SpawnEntity("MobHuman", latticeCoords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            var altarUid = entMan.SpawnEntity(AltarProtoId, latticeCoords);
            var altarComp = entMan.GetComponent<ClockworkAltarComponent>(altarUid);
            var altarXform = entMan.GetComponent<TransformComponent>(altarUid);
            if (!altarXform.Anchored)
                xformSys.AnchorEntity((altarUid, altarXform));

            var shardUid = entMan.SpawnEntity(ShardProtoId, latticeCoords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, shardUid), Is.True);

            Assert.That(heartSys.CanSummonHeartOnAltar((altarUid, altarComp), shardUid, cultist, quiet: true), Is.False);

            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CelestialPartsProtectedFromNonCultistsAndContainers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var pullingSys = server.System<PullingSystem>();
        var entityStorageSys = server.System<Content.Server.Storage.EntitySystems.EntityStorageSystem>();
        var disposalSys = server.System<Content.Server.Disposal.Unit.DisposalUnitSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var mapSys = server.System<SharedMapSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        await server.WaitAssertion(() =>
        {
            EnsureFloor3x3(mapSys, map.Grid, coords);
            var ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            var rule = entMan.GetComponent<ClockworkCultRuleComponent>(ruleEnt);

            var nonCultist = entMan.SpawnEntity("MobHuman", coords);
            var cultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 0)));
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            var dial = entMan.SpawnEntity("SunriseClockworkSealDial", coords);
            var upper = entMan.SpawnEntity("SunriseClockworkSealUpper", coords);
            var lower = entMan.SpawnEntity("SunriseClockworkSealLower", coords);

            // 1. Не-культист НЕ может тащить ни одну из трёх деталей; повторный спам перетаскиванием не бьёт уроном из-за кулдауна.
            var dmgSys = server.System<DamageableSystem>();
            var dmgBefore = dmgSys.GetAllDamage(nonCultist).GetTotal();
            Assert.That(pullingSys.TryStartPull(nonCultist, dial), Is.False);
            var dmgAfterFirstPull = dmgSys.GetAllDamage(nonCultist).GetTotal();
            Assert.That(dmgAfterFirstPull, Is.GreaterThan(dmgBefore));
            Assert.That(pullingSys.TryStartPull(nonCultist, dial), Is.False);
            Assert.That(dmgSys.GetAllDamage(nonCultist).GetTotal(), Is.EqualTo(dmgAfterFirstPull));
            Assert.That(pullingSys.TryStartPull(nonCultist, upper), Is.False);
            Assert.That(pullingSys.TryStartPull(nonCultist, lower), Is.False);

            // Культист может тащить детали.
            Assert.That(pullingSys.TryStartPull(cultist, dial), Is.True);
            pullingSys.TryStopPull(dial, entMan.GetComponent<Content.Shared.Movement.Pulling.Components.PullableComponent>(dial), cultist);

            // 2. Не-культист НЕ может закрыть пустой ящик поверх детали (EntityStorage).
            var crate = entMan.SpawnEntity("CrateGenericSteel", coords);
            var crateStorage = entMan.GetComponent<Content.Shared.Storage.Components.EntityStorageComponent>(crate);
            Assert.That(entityStorageSys.TryOpenStorage(nonCultist, crate), Is.True);
            Assert.That(entityStorageSys.TryCloseStorage(crate, nonCultist), Is.True);
            Assert.That(crateStorage.Contents.Contains(upper), Is.False);
            Assert.That(crateStorage.Contents.Contains(dial), Is.False);

            // Культист может сложить деталь в ящик при закрытии.
            Assert.That(entityStorageSys.TryOpenStorage(cultist, crate), Is.True);
            Assert.That(entityStorageSys.TryCloseStorage(crate, cultist), Is.True);
            Assert.That(crateStorage.Contents.Contains(upper), Is.True);
            Assert.That(entityStorageSys.TryOpenStorage(cultist, crate), Is.True);

            // 3. Культист может положить деталь из руки в рюкзак на полу; не-культист НЕ может положить деталь в рюкзак оглушённого культиста.
            var handsSys = server.System<SharedHandsSystem>();
            var storageSys = server.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>();
            var inventorySys = server.System<Content.Shared.Inventory.InventorySystem>();
            var stunSys = server.System<SharedStunSystem>();
            var containerSys = server.System<Robust.Shared.Containers.SharedContainerSystem>();

            var floorBackpack = entMan.SpawnEntity("ClothingBackpack", coords.Offset(new Vector2(1, 0)));
            Assert.That(handsSys.TryPickupAnyHand(cultist, upper), Is.True);
            Assert.That(storageSys.Insert(floorBackpack, upper, out _, user: cultist), Is.True);
            Assert.That(containerSys.TryRemoveFromContainer(upper), Is.True);
            xformSys.SetCoordinates(upper, coords);

            var stunnedCultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 0)));
            Assert.That(cultistSys.TryConvertCultist(stunnedCultist, giveConversionItem: false, rule: rule), Is.True);
            var cultistBackpack = entMan.SpawnEntity("ClothingBackpack", coords.Offset(new Vector2(1, 0)));
            Assert.That(inventorySys.TryEquip(stunnedCultist, stunnedCultist, cultistBackpack, "back", silent: true, force: true), Is.True);
            stunSys.TryAddStunDuration(stunnedCultist, TimeSpan.FromSeconds(5));
            Assert.That(storageSys.Insert(cultistBackpack, upper, out _, user: nonCultist), Is.False);
            Assert.That(containerSys.IsEntityInContainer(upper), Is.False);

            // 4. Запрещена вставка детали в сторонние контейнеры (Bin).
            var paperBin = entMan.SpawnEntity("PaperBin", coords.Offset(new Vector2(-1, 0)));
            var binSys = server.System<Content.Shared.Storage.EntitySystems.BinSystem>();
            Assert.That(binSys.TryInsertIntoBin(paperBin, upper), Is.False);

            // 5. Не-культист НЕ может закинуть деталь в мусоропровод (DisposalUnit).
            var disposal = entMan.SpawnEntity("DisposalUnit", coords.Offset(new Vector2(0, 1)));
            var disposalComp = entMan.GetComponent<Content.Shared.Disposal.Components.DisposalUnitComponent>(disposal);
            var disposalXform = entMan.GetComponent<TransformComponent>(disposal);
            if (!disposalXform.Anchored)
                xformSys.AnchorEntity((disposal, disposalXform));

            var canDropEv = new Content.Shared.DragDrop.CanDropTargetEvent(nonCultist, lower);
            entMan.EventBus.RaiseLocalEvent(disposal, ref canDropEv);
            Assert.That(canDropEv.CanDrop, Is.False);

            var dragDropEv = new Content.Shared.DragDrop.DragDropTargetEvent(nonCultist, lower);
            entMan.EventBus.RaiseLocalEvent(disposal, ref dragDropEv);
            Assert.That(dragDropEv.Handled, Is.False);
            Assert.That(disposalComp.Container?.Contains(lower) ?? false, Is.False);

            // 6. CheckPartsStationBounds корректно извлекает деталь из контейнера за пределами грида и возвращает на грид.
            var heartSys = server.System<HeartOfRatvarSystem>();
            var tempHeart = entMan.SpawnEntity(HeartProtoId, coords.Offset(new Vector2(1, -1)));
            var tempWarp = entMan.SpawnEntity("WarpPoint", coords.Offset(new Vector2(0, -1)));
            entMan.GetComponent<Content.Shared.Warps.WarpPointComponent>(tempWarp).Location = "TestContainerReturn";
            Assert.That(handsSys.TryPickupAnyHand(cultist, upper), Is.True);
            xformSys.SetMapCoordinates(cultist, new MapCoordinates(new Vector2(500, 500), map.MapId));
            Assert.That(containerSys.IsEntityInContainer(upper), Is.True);
            heartSys.CheckPartsStationBounds();
            Assert.That(containerSys.IsEntityInContainer(upper), Is.False);
            Assert.That(entMan.GetComponent<TransformComponent>(upper).GridUid, Is.EqualTo(map.Grid.Owner));

            entMan.DeleteEntity(tempHeart);
            entMan.DeleteEntity(tempWarp);
            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Тест 8: ЭМИ-пульс Сердца бьёт по живым не-культистам и их носимой экипировке, а также по киборгам,
    /// не затрагивая культистов, священников и стационарную электронику комнаты (APC и лампы).
    /// </summary>
    [Test]
    public async Task HeartEnchantEmpPulseAffectsMobsAndEquipmentOnlyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var invSys = server.System<Content.Shared.Inventory.InventorySystem>();
        var powerCellSys = server.System<Content.Shared.PowerCell.PowerCellSystem>();
        var batterySys = server.System<Content.Shared.Power.EntitySystems.SharedBatterySystem>();
        var mapSys = server.System<SharedMapSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid ruleEnt = default;
        EntityUid heartUid = default;
        EntityUid enemy = default;
        EntityUid enemyHeadset = default;
        EntityUid cultist = default;
        EntityUid cultistHeadset = default;
        EntityUid chaplain = default;
        EntityUid chaplainHeadset = default;
        EntityUid borg = default;
        EntityUid apc = default;
        EntityUid light = default;

        await server.WaitAssertion(() =>
        {
            EnsureFloor3x3(mapSys, map.Grid, coords);
            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            var rule = entMan.GetComponent<ClockworkCultRuleComponent>(ruleEnt);

            cultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 0)));
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);
            cultistHeadset = entMan.SpawnEntity("ClothingHeadsetService", coords);
            Assert.That(invSys.TryEquip(cultist, cultist, cultistHeadset, "ears", silent: true, force: true), Is.True);

            enemy = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(-1, 0)));
            enemyHeadset = entMan.SpawnEntity("ClothingHeadsetService", coords);
            Assert.That(invSys.TryEquip(enemy, enemy, enemyHeadset, "ears", silent: true, force: true), Is.True);

            chaplain = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0, 1)));
            entMan.EnsureComponent<BibleUserComponent>(chaplain);
            chaplainHeadset = entMan.SpawnEntity("ClothingHeadsetService", coords);
            Assert.That(invSys.TryEquip(chaplain, chaplain, chaplainHeadset, "ears", silent: true, force: true), Is.True);

            borg = entMan.SpawnEntity("PlayerBorgBattery", coords.Offset(new Vector2(0, -1)));
            apc = entMan.SpawnEntity("APCBasic", coords.Offset(new Vector2(2, 0)));
            light = entMan.SpawnEntity("PoweredFloorlight", coords.Offset(new Vector2(-2, 0)));

            heartUid = entMan.SpawnEntity(HeartProtoId, coords);
            var heartComp = entMan.GetComponent<HeartOfRatvarComponent>(heartUid);
            heartComp.CurseDial = false;
            heartComp.PulseInterval = TimeSpan.FromSeconds(1);
            heartComp.NextPulse = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime + TimeSpan.FromSeconds(0.5);

            Assert.That(enchantSys.TryApplyEnchant(heartUid, heartComp.EmpEnchantId, cultist), Is.True);
        });

        await pair.RunSeconds(0.7f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<Content.Shared.Emp.EmpDisabledComponent>(enemyHeadset), Is.True);
            Assert.That(powerCellSys.TryGetBatteryFromSlot(borg, out var borgBattery), Is.True);
            Assert.That(batterySys.GetCharge(borgBattery!.Value.AsNullable()), Is.LessThan(borgBattery.Value.Comp.MaxCharge));

            Assert.That(entMan.HasComponent<Content.Shared.Emp.EmpDisabledComponent>(cultistHeadset), Is.False);
            Assert.That(entMan.HasComponent<Content.Shared.Emp.EmpDisabledComponent>(chaplainHeadset), Is.False);
            Assert.That(entMan.HasComponent<Content.Shared.Emp.EmpDisabledComponent>(apc), Is.False);
            Assert.That(entMan.HasComponent<Content.Shared.Emp.EmpDisabledComponent>(light), Is.False);

            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }
}
