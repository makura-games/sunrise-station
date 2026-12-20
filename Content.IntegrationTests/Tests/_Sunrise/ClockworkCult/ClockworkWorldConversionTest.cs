using System.Collections.Generic;
using System.Numerics;
using Content.Client._Sunrise.Effects;
using Content.IntegrationTests.Tests._Sunrise.WorldConversion;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.NPC.HTN;
using Content.Server.Polymorph.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Effects;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Bible.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mindshield.Components;
using Content.Shared.Polymorph;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Stacks;
using Robust.Client.Graphics;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkWorldConversionTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: worldConversionMap
          id: SunriseTestRatvarNeutralCheck
          defaultFloorTile: FloorWood
        """;

    [Test]
    public async Task RatvarWaveDoesNotTriggerScreenPulseOverlay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var conversion = server.System<WorldConversionSystem>();
        var originalBody = pair.Player!.AttachedEntity;
        var started = false;

        try
        {
            await server.WaitPost(() =>
            {
                SunriseTestHelpers.EnsureFloor(server.System<SharedMapSystem>(),
                    server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 3);
                var player = em.SpawnEntity("MobHuman", map.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player, player);
                started = conversion.TryStartWaveFromPrototype(
                    server.System<SharedTransformSystem>().ToMapCoordinates(map.GridCoords),
                    "SunriseRatvarWave", duration: 0.6f, radius: 2);
            });

            await server.WaitAssertion(() => Assert.That(started, Is.True));
            await pair.RunSeconds(0.3f);
            await pair.Client.WaitAssertion(() =>
                Assert.That(pair.Client.ResolveDependency<IOverlayManager>().HasOverlay<SunriseScreenPulseOverlay>(), Is.False));
            await WorldConversionWaveTest.RunWaveToCompletion(pair, conversion);
        }
        finally
        {
            await server.WaitPost(() =>
                server.PlayerMan.SetAttachedEntity(pair.Player,
                    originalBody is { } uid && em.EntityExists(uid) ? uid : null));
        }

        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ClockworkConversionCollapsesAnomaliesAndPreservesRunicSheetsAndSecretDoors(bool wave)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var conversion = server.System<WorldConversionSystem>();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        EntityUid anomaly = default, metal = default, wall = default, reinforced = default;
        var anomalyQueuedAfterNeutral = true;
        var waveStarted = false;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 5);
            var center = maps.GridTileToLocal(map.Grid, map.Grid.Comp, Vector2i.Zero);
            anomaly = em.SpawnEntity("AnomalyPyroclastic", center);
            metal = em.SpawnEntity("CultRunicMetal", center.Offset(Vector2.UnitY));
            server.System<SharedStackSystem>().SetCount((metal, em.GetComponent<StackComponent>(metal)), 7);
            wall = em.SpawnEntity("SunriseWallSolidFalse", center.Offset(Vector2.UnitX));
            reinforced = em.SpawnEntity("ReinforcedSecretDoor", center.Offset(-Vector2.UnitX));
        });

        await pair.RunTicksSync(2);

        await server.WaitPost(() =>
        {
            var center = maps.GridTileToLocal(map.Grid, map.Grid.Comp, Vector2i.Zero);
            if (wave)
            {
                var coords = server.System<SharedTransformSystem>().ToMapCoordinates(center);
                waveStarted = conversion.TryStartWaveFromPrototype(coords, "SunriseRatvarWave", duration: 0.6f, radius: 3.5f);
            }
            else
            {
                conversion.ConvertArea(center, 3.5f, "SunriseTestRatvarNeutralCheck", playEffect: false);
                anomalyQueuedAfterNeutral = em.IsQueuedForDeletion(anomaly);
                conversion.ConvertArea(center, 3.5f, "ClockworkWorldConversion", playEffect: false);
            }
        });

        await server.WaitAssertion(() =>
        {
            if (wave)
                Assert.That(waveStarted, Is.True);
            else
                Assert.That(anomalyQueuedAfterNeutral, Is.False);
        });

        if (wave)
            await WorldConversionWaveTest.RunWaveToCompletion(pair, conversion);

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(anomaly), Is.True, "Аномалия не схлопнулась");
            Assert.That(em.Deleted(metal), Is.True, "Остался рунический металл");
            Assert.That(em.Deleted(wall), Is.True, "Осталась обычная фальшстена");
            Assert.That(em.Deleted(reinforced), Is.True, "Осталась укреплённая фальшстена");

            var walls = 0;
            var sheets = 0;
            var query = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var transform))
            {
                if (transform.MapID != map.MapId)
                    continue;

                var id = meta.EntityPrototype?.ID;
                if (id == "WallClockFalse")
                    walls++;
                if (id == "SheetBrass")
                    sheets += em.GetComponent<StackComponent>(uid).Count;
                Assert.That(id, Does.Not.StartWith("AnomalyCore"));
            }

            Assert.That(walls, Is.EqualTo(2));
            Assert.That(sheets, Is.EqualTo(7));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Проверяет карты замен культовых прототипов волн и изоляцию переопределённых настроек.</summary>
    [TestCase("SunriseRatvarWave", "FloorBrass", "WallClock", "PinionAirlock")]
    [TestCase("SunriseBloodCultWave", "CultFloor", "WallCult", "AirlockGlassCult")]
    public async Task CultWavePrototypesConvertEnvironmentWithoutMutatingPrototype(
        string waveId,
        string floorId,
        string wallId,
        string doorId)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var conversion = server.System<WorldConversionSystem>();
        var maps = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        EntityUid wall = default, door = default, outside = default, protectedWall = default;
        var firstStarted = false;
        var overlapStarted = true;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 5);
            var coords = maps.GridTileToLocal(map.Grid, map.Grid.Comp, Vector2i.Zero);
            var center = transform.ToMapCoordinates(coords);
            wall = em.SpawnEntity("WallSolid", coords.Offset(Vector2.UnitX));
            door = em.SpawnEntity("Airlock", coords.Offset(2 * Vector2.UnitX));
            outside = em.SpawnEntity("WallSolid", coords.Offset(4 * Vector2.UnitX));
            protectedWall = em.SpawnEntity("WallCultIndestructible", coords.Offset(-Vector2.UnitX));
            firstStarted = conversion.TryStartWaveFromPrototype(center, waveId, duration: 0.6f, radius: 3.5f);
            overlapStarted = conversion.TryStartWaveFromPrototype(center, waveId);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(firstStarted, Is.True);
            Assert.That(overlapStarted, Is.False);
            var original = prototypes.Index<WorldConversionWavePrototype>(waveId);
            Assert.That(original.Settings.Duration, Is.EqualTo(19));
            Assert.That(original.Settings.Radius, Is.Null);
        });

        await WorldConversionWaveTest.RunWaveToCompletion(pair, conversion);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(wall) || em.IsQueuedForDeletion(wall), Is.True);
            Assert.That(em.Deleted(door) || em.IsQueuedForDeletion(door), Is.True);
            Assert.That(em.Deleted(outside) || em.IsQueuedForDeletion(outside), Is.False);
            Assert.That(em.Deleted(protectedWall) || em.IsQueuedForDeletion(protectedWall), Is.False);
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile.TypeId, Is.EqualTo(tiles[floorId].TileId));
            Assert.That(maps.GetTileRef(map.Grid, new Vector2i(4, 0)).Tile.TypeId, Is.EqualTo(tiles["FloorSteel"].TileId));

            var converted = new HashSet<string>();
            var query = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapID == map.MapId && meta.EntityPrototype is { } prototype)
                    converted.Add(prototype.ID);
            }
            Assert.That(converted, Does.Contain(wallId));
            Assert.That(converted, Does.Contain(doorId));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Полиморф затрагивает только гуманоидов в радиусе, переносит разум и не повторяется на новом теле.</summary>
    [TestCase("SunriseMouseWave", "MobMouse")]
    [TestCase("SunriseFelinidWave", "MobFelinid")]
    public async Task HumanoidWavePrototypesUseNativePolymorphAndTransferMind(string waveId, string target)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var conversion = server.System<WorldConversionSystem>();
        var maps = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var minds = server.System<SharedMindSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        EntityUid humanoid = default, outside = default, paper = default, mind = default, child = default;
        MapCoordinates center = default;
        var startedFirst = false;
        var startedSecond = false;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 5);
            var coords = maps.GridTileToLocal(map.Grid, map.Grid.Comp, Vector2i.Zero);
            center = transform.ToMapCoordinates(coords);
            humanoid = em.SpawnEntity("MobHuman", coords.Offset(Vector2.UnitX));
            mind = minds.CreateMind(null, "Wave polymorph").Owner;
            minds.TransferTo(mind, humanoid);
            outside = em.SpawnEntity("MobHuman", coords.Offset(4 * Vector2.UnitX));
            paper = em.SpawnEntity("Paper", coords);
            startedFirst = conversion.TryStartWaveFromPrototype(center, waveId, duration: 0.6f, radius: 2);
        });

        await server.WaitAssertion(() => Assert.That(startedFirst, Is.True));
        await WorldConversionWaveTest.RunWaveToCompletion(pair, conversion);
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<MetaDataComponent>(outside).EntityPrototype!.ID, Is.EqualTo("MobHuman"));
            Assert.That(em.Deleted(paper), Is.False);
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile.TypeId, Is.EqualTo(tiles["FloorSteel"].TileId));
            child = em.GetComponent<MindComponent>(mind).OwnedEntity!.Value;
            Assert.That(child, Is.Not.EqualTo(humanoid));
            Assert.That(em.GetComponent<MetaDataComponent>(child).EntityPrototype!.ID, Is.EqualTo(target));
            Assert.That(em.GetComponent<PolymorphedEntityComponent>(child).Parent, Is.EqualTo(humanoid));
            if (target == "MobFelinid")
                Assert.That(em.GetComponent<HumanoidProfileComponent>(child).Species.Id, Is.EqualTo("Felinid"));
        });

        await server.WaitPost(() =>
            startedSecond = conversion.TryStartWaveFromPrototype(center, waveId, duration: 0.6f, radius: 2));
        await server.WaitAssertion(() => Assert.That(startedSecond, Is.True));
        await WorldConversionWaveTest.RunWaveToCompletion(pair, conversion);
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(child));
            Assert.That(em.GetComponent<PolymorphedEntityComponent>(child).Parent, Is.EqualTo(humanoid));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет маппинг станционной конверсии (тройные шлюзы, направленные окна, стены) и финальную волну Ратвара.
    /// </summary>
    [Test]
    public async Task RatvarFinalWaveConvertsStructuresMobsItemsAndAnimals()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var worldConv = server.System<WorldConversionSystem>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var containerSys = server.System<SharedContainerSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pointLights = server.System<SharedPointLightSystem>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var dirWindowRot = Angle.FromDegrees(90);

        EntityUid indestructibleWall = default, normalHeathen = default, mindShieldHeathen = default, chaplain = default;
        EntityUid cultist = default, borgUid = default, scarabUid = default, aiCoreUid = default, mouse = default, ian = default;
        var otherCorgis = new List<EntityUid>();
        EntityUid waveMech = default, floorItem = default, storedItem = default, storedLight = default;
        EntityUid chaplainHeldItem = default;
        var chaplainPickedUp = false;
        var cultistConverted = false;
        var storedInserted = false;
        var storedLightInserted = false;
        var waveStarted = false;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(mapSys, tiles, map.Grid, coords, 6);

            em.SpawnEntity("WallSolid", coords.Offset(new Vector2(2, 0)));
            em.SpawnEntity("WallReinforced", coords.Offset(new Vector2(3, 0)));
            var dirWindow = em.SpawnEntity("WindowDirectional", coords.Offset(new Vector2(-2, 0)));
            xformSys.SetLocalRotation(dirWindow, dirWindowRot);
            em.SpawnEntity("TripleGlassAirlock", coords.Offset(new Vector2(0, 3)));
            em.SpawnEntity("Table", coords.Offset(new Vector2(0, -2)));
            em.SpawnEntity("Chair", coords.Offset(new Vector2(1, -2)));
            indestructibleWall = em.SpawnEntity("WallPlastitaniumIndestructible", coords.Offset(new Vector2(-3, 0)));

            normalHeathen = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 0)));
            mindShieldHeathen = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(-1, 0)));
            em.EnsureComponent<MindShieldComponent>(mindShieldHeathen);
            chaplain = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(0, 1)));
            em.EnsureComponent<BibleUserComponent>(chaplain);
            chaplainHeldItem = em.SpawnEntity("Wrench", coords);
            chaplainPickedUp = server.System<SharedHandsSystem>().TryPickupAnyHand(chaplain, chaplainHeldItem);
            cultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(0, -1)));
            cultistConverted = cultistSys.TryConvertCultist(cultist, giveConversionItem: false);

            borgUid = em.SpawnEntity("PlayerBorgBattery", coords.Offset(new Vector2(2, 1)));
            scarabUid = em.SpawnEntity("SunriseMobCogscarab", coords.Offset(new Vector2(-2, 1)));

            aiCoreUid = em.SpawnEntity("PlayerStationAi", coords.Offset(new Vector2(0, 2)));
            var aiBrain = em.SpawnEntity("StationAiBrain", coords);
            var (aiMind, _) = mindSys.CreateMind(null, "WaveAiMind");
            mindSys.TransferTo(aiMind, aiBrain, ghostCheckOverride: true);
            var aiSlot = containerSys.GetContainer(aiCoreUid, StationAiCoreComponent.Container);
            containerSys.Insert(aiBrain, aiSlot);

            mouse = em.SpawnEntity("MobMouse", coords.Offset(new Vector2(1, 1)));
            var (mouseMind, _) = mindSys.CreateMind(null, "MouseMind");
            mindSys.TransferTo(mouseMind, mouse, ghostCheckOverride: true);
            ian = em.SpawnEntity("MobCorgiIan", coords.Offset(new Vector2(-1, 1)));
            foreach (var id in new[] { "MobCorgi", "MobCorgiPuppy", "MobCorgiIanPup", "MobCorgiLisa" })
            {
                var corgi = em.SpawnEntity(id, coords.Offset(new Vector2(-1, 1)));
                em.RemoveComponent<HTNComponent>(corgi);
                otherCorgis.Add(corgi);
            }

            waveMech = em.SpawnEntity("MechRipley", coords.Offset(new Vector2(-3, -3)));
            floorItem = em.SpawnEntity("Wrench", coords.Offset(new Vector2(3, -2)));
            var backpack = em.SpawnEntity("ClothingBackpack", coords.Offset(new Vector2(3, -2)));
            storedItem = em.SpawnEntity("Wrench", coords);
            storedLight = em.SpawnEntity("Wrench", coords);
            storedInserted = containerSys.Insert(storedItem, containerSys.EnsureContainer<ContainerSlot>(backpack, "stage2-item"));
            storedLightInserted = containerSys.Insert(storedLight, containerSys.EnsureContainer<ContainerSlot>(backpack, "stage2-light"));
            var light = pointLights.EnsureLight(storedLight);
            pointLights.SetEnabled(storedLight, false, light);
            pointLights.SetRadius(storedLight, 5f, light);
            pointLights.SetEnergy(storedLight, 2f, light);

            waveStarted = worldConv.TryStartWaveFromPrototype(
                xformSys.ToMapCoordinates(coords), "SunriseRatvarWave", duration: 0.6f);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(chaplainPickedUp, Is.True);
            Assert.That(cultistConverted, Is.True);
            Assert.That(storedInserted, Is.True);
            Assert.That(storedLightInserted, Is.True);
            Assert.That(waveStarted, Is.True);
        });

        await WorldConversionWaveTest.RunWaveToCompletion(pair, worldConv);

        await server.WaitAssertion(() =>
        {
            var ids = new Dictionary<string, int>();
            Angle? convertedDirRot = null;
            var query = em.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapID != map.MapId || meta.EntityPrototype == null)
                    continue;
                var id = meta.EntityPrototype.ID;
                ids[id] = ids.GetValueOrDefault(id) + 1;
                if (id == "SunriseWindowClockworkDirectional")
                    convertedDirRot = xform.LocalRotation;
            }

            Assert.That(ids.GetValueOrDefault("WallClock"), Is.GreaterThanOrEqualTo(1));
            Assert.That(ids.GetValueOrDefault("WallClockReinforced"), Is.GreaterThanOrEqualTo(1));
            Assert.That(ids.GetValueOrDefault("PinionAirlockGlass"), Is.EqualTo(3));
            Assert.That(convertedDirRot, Is.EqualTo(dirWindowRot));
            Assert.That(ids.GetValueOrDefault("TableBrass"), Is.GreaterThanOrEqualTo(1));
            Assert.That(ids.GetValueOrDefault("ChairBrass"), Is.GreaterThanOrEqualTo(1));
            Assert.That(ids.GetValueOrDefault("SunriseClockworkFloorConvertEffect"), Is.Zero);
            Assert.That(em.EntityExists(indestructibleWall), Is.True);

            Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(normalHeathen), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(normalHeathen), Is.True);
            Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(mindShieldHeathen), Is.True);
            Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(chaplain), Is.True);
            Assert.That(containerSys.IsEntityInContainer(chaplainHeldItem), Is.False);
            Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(cultist), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(borgUid), Is.True);
            Assert.That(em.HasComponent<ClockworkBorgComponent>(borgUid), Is.True);
            Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(scarabUid), Is.False);
            Assert.That(em.HasComponent<ClockworkConvertedAiCoreComponent>(aiCoreUid), Is.True);
            Assert.That(em.HasComponent<ClockworkMechComponent>(waveMech), Is.True);
            Assert.That(em.HasComponent<SunriseSpriteTintComponent>(floorItem), Is.True);
            Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(floorItem), Is.False);
            Assert.That(em.HasComponent<SunriseSpriteTintComponent>(storedItem), Is.False);
            Assert.That(em.HasComponent<SunriseSpriteTintComponent>(storedLight), Is.False);

            Assert.That(pointLights.TryGetLight(storedLight, out var light), Is.True);
            Assert.That(light!.Color, Is.EqualTo(Color.FromHex("#FFD700")));
            Assert.That(light.Enabled, Is.False);
            Assert.That(light.Radius, Is.EqualTo(5f));
            Assert.That(light.Energy, Is.EqualTo(2f));

            Assert.That(em.EntityExists(mouse), Is.False);
            Assert.That(em.EntityExists(ian), Is.False);
            foreach (var corgi in otherCorgis)
                Assert.That(em.EntityExists(corgi), Is.True);
            Assert.That(ids.GetValueOrDefault("SunriseMobClockworkMouse"), Is.EqualTo(1));
            Assert.That(ids.GetValueOrDefault("SunriseMobClockworkIan"), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }
}
