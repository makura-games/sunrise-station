using Content.Server.Pinpointer;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.Effects;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.Effects;
using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared.EntityEffects;
using Content.IntegrationTests.Pair;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server._Sunrise.ClockworkCult.Ratvar;
using Content.Server._Sunrise.WorldConversion;
using Content.Server._Sunrise.ClockworkCult.Silicons;
using Content.Server._Sunrise.Mech;
using Content.Shared.Bed.Sleep;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.RoundEnd;
using Content.Server.Singularity.EntitySystems;
using Content.Server.Station.Systems;
using Content.Server.Storage.EntitySystems;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared._Sunrise.ClockworkCult.UI;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.AlertLevel;
using Content.Shared.Bible.Components;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DragDrop;
using Content.Shared.Emp;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mech.Components;
using Content.Shared.Mind;
using Content.Shared.Mindshield.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Parallax;
using Content.Shared.Pinpointer;
using Content.Shared.Roles;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Singularity.Components;
using Content.Shared.Speech.Muting;
using Content.Shared.Standing;
using Content.Shared.StatusEffectNew;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Content.Shared.Vehicle.Systems;
using Content.Shared.Station.Components;
using Content.Shared.Wall;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkHeartAndAscensionTest
{
    private static readonly EntProtoId ClockworkGameRuleProtoId = "ClockworkCult";
    private static readonly EntProtoId AltarProtoId = "SunriseAltarCredence";
    private static readonly EntProtoId HeartProtoId = "SunriseHeartOfRatvar";
    private static readonly EntProtoId ShardProtoId = "SunriseStrangeShard";
    private static readonly ProtoId<EntityEffectPrototype> RatvarConsumeEffect = "SunriseRatvarConsume";

    /// <summary>Проверяет самостоятельные ауры Ратвара: видимость через стекло, перенос разума и остановку импульсов.</summary>
    [TestCase("SunriseMobClockworkMarauder")]
    [TestCase("SunriseMobCogscarab")]
    [TestCase("PlayerBorgBattery")]
    public async Task RatvarPrototypeAurasAndMindTransferTest(string bodyPrototype)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var timing = server.ResolveDependency<IGameTiming>();
        var minds = server.System<SharedMindSystem>();
        EntityUid ratvar = default, visible = default, blocked = default, victim = default, mind = default;
        EntityUid absentBody = default, absentMind = default, observer = default;
        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            ClockworkTestSetup.EnsureFloor(maps, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 9);
            var center = maps.GridTileToLocal(map.Grid, map.Grid.Comp, Vector2i.Zero);
            ratvar = em.SpawnEntity("SunriseRatvarJusticiar", center);
            var settings = em.GetComponent<RatvarJusticiarComponent>(ratvar);
            settings.MoveSpeed = 0;
            settings.NextConversion = TimeSpan.MaxValue;
            settings.NextConsume = TimeSpan.MaxValue;
            settings.NextMesmerize = TimeSpan.Zero;
            var effects = server.ResolveDependency<IPrototypeManager>().Index(RatvarConsumeEffect);
            settings.ConsumeEffects = server.ResolveDependency<Robust.Shared.Serialization.Manager.ISerializationManager>()
                .CreateCopy(effects.Effects, notNullableOverride: true);
            settings.ConsumeEffects.OfType<SunriseReplaceBody>().Single().Prototypes = [bodyPrototype];
            visible = em.SpawnEntity("MobHuman", center.Offset(new Vector2(0, 7)));
            blocked = em.SpawnEntity("MobHuman", center.Offset(new Vector2(7, 0)));
            em.SpawnEntity("Window", center.Offset(new Vector2(0, 3)));
            em.SpawnEntity("WallSolid", center.Offset(new Vector2(3, 0)));
        });
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<StunnedComponent>(visible), Is.True);
            Assert.That(em.HasComponent<StunnedComponent>(blocked), Is.False);
            var center = em.GetComponent<TransformComponent>(ratvar).Coordinates;
            victim = em.SpawnEntity("MobHuman", center.Offset(new Vector2(-2, 0)));
            em.EnsureComponent<MindShieldComponent>(victim);
            var created = minds.CreateMind(null, "Ratvar aura");
            mind = created.Owner;
            minds.TransferTo(mind, victim);
            em.GetComponent<RatvarJusticiarComponent>(ratvar).NextConsume = timing.CurTime;
            absentBody = em.SpawnEntity("MobHuman", center.Offset(new Vector2(0, -2)));
            observer = em.SpawnEntity("MobObserver", center.Offset(new Vector2(0, -6)));
            var visiting = minds.CreateMind(null, "Наблюдатель");
            absentMind = visiting.Owner;
            minds.TransferTo(absentMind, absentBody);
            minds.Visit(absentMind, observer, visiting.Comp);
        });
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(victim) || em.IsQueuedForDeletion(victim), Is.True);
            var absent = em.GetComponent<MindComponent>(absentMind);
            Assert.That(absent.OwnedEntity, Is.EqualTo(absentBody));
            Assert.That(absent.VisitingEntity, Is.EqualTo(observer));
            Assert.That(em.HasComponent<ClockworkCultistComponent>(absentBody), Is.False);
            var replacement = em.GetComponent<MindComponent>(mind).OwnedEntity!.Value;
            Assert.That(replacement, Is.Not.EqualTo(victim));
            Assert.That(em.HasComponent<ClockworkCultistComponent>(replacement), Is.True);
            Assert.That(em.GetComponent<MetaDataComponent>(replacement).EntityPrototype!.ID,
                Is.EqualTo(bodyPrototype));
            var roles = em.GetComponent<MindComponent>(mind).MindRoleContainer.ContainedEntities;
            Assert.That(roles.Count(role => em.GetComponent<MetaDataComponent>(role).EntityPrototype!.ID == "MindRoleClockworkCultist"), Is.EqualTo(1));
            server.System<RatvarJusticiarSystem>().SetEnabled((ratvar, null), false);
            var settings = em.GetComponent<RatvarJusticiarComponent>(ratvar);
            settings.NextMesmerize = TimeSpan.Zero;
            settings.NextConsume = TimeSpan.Zero;
            blocked = em.SpawnEntity("MobHuman",
                em.GetComponent<TransformComponent>(ratvar).Coordinates.Offset(new Vector2(0, -7)));
        });
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
            Assert.That(em.HasComponent<StunnedComponent>(blocked), Is.False));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HeartGlowUsesServerAgeOnLatePvsArrival()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (server, client) = pair;
        var entities = server.EntMan;
        var nearby = await pair.CreateTestMap();
        var remote = await pair.CreateTestMap();
        var originalBody = pair.Player!.AttachedEntity;
        var pvsEnabled = server.CfgMan.GetCVar(Robust.Shared.CVars.NetPVS);
        EntityUid observer = default, heart = default;

        try
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(Robust.Shared.CVars.NetPVS, true);
                observer = entities.SpawnEntity("MobHuman", nearby.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player, observer);

                heart = entities.SpawnEntity(HeartProtoId, remote.GridCoords);
                var component = entities.GetComponent<HeartOfRatvarComponent>(heart);
                component.CurseDial = false;
                component.NextPulse = TimeSpan.Zero;
            });
            await pair.RunSeconds(0.35f);

            NetEntity netPulse = default;
            await server.WaitAssertion(() =>
            {
                var prototype = entities.GetComponent<HeartOfRatvarComponent>(heart).PulseEffectPrototype;
                netPulse = entities.GetNetEntity(GetShockWaves(entities, prototype.Id).Single());
            });
            await client.WaitAssertion(() => Assert.That(client.EntMan.TryGetEntity(netPulse, out _), Is.False));

            await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(observer, remote.GridCoords));
            await pair.RunTicksSync(4);
            await client.WaitAssertion(() =>
            {
                var pulse = client.EntMan.GetEntity(netPulse);
                client.System<Content.Client._Sunrise.ClockworkCult.HeartOfRatvarVisualizerSystem>().FrameUpdate(0f);
                var sprite = client.EntMan.GetComponent<Robust.Client.GameObjects.SpriteComponent>(pulse);
                Assert.That(sprite[0].AnimationFrame, Is.GreaterThanOrEqualTo(6));
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.PlayerMan.SetAttachedEntity(pair.Player,
                    originalBody is { } uid && entities.EntityExists(uid) ? uid : null);
                server.CfgMan.SetCVar(Robust.Shared.CVars.NetPVS, pvsEnabled);
            });
        }

        await pair.CleanReturnAsync();
    }

    private static EntityUid[] GetShockWaves(IEntityManager em, string prototype)
    {
        var waves = new List<EntityUid>();
        var query = em.EntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var metadata))
        {
            if (metadata.EntityPrototype?.ID == prototype)
                waves.Add(uid);
        }

        return waves.ToArray();
    }

    private static async Task WaitForConversion(TestPair pair, WorldConversionSystem worldConv)
    {
        for (var i = 0; i < 40; i++)
        {
            await pair.RunTicksSync(3);
            var pending = false;
            await pair.Server.WaitAssertion(() => pending = worldConv.HasPendingConversions);
            if (!pending)
                return;
        }

        Assert.Fail("World conversion wave did not finish in time.");
    }

    /// <summary>
    /// Проверяет призыв Сердца (проверка 3×3, lattice, перепроверка EUI, выталкивание), запрет дубля и откат при разрушении Сердца/Ковчега.
    /// </summary>
    [Test]
    public async Task HeartSummonDestructionAndRollbackTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var damageSys = server.System<DamageableSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
        var originalAttached = server.PlayerMan.GetSessionById(pair.Player!.UserId).AttachedEntity;

        EntityUid ruleEnt = default, cultist = default, nonCultist = default, otherBody = default;
        EntityUid altar = default, shard = default;
        ClockworkCultRuleComponent rule = default!;

        try
        {
            await server.WaitAssertion(() =>
            {
                ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, coords, 3);
                ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
                ticker.StartGameRule(ruleEnt);
                rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
                rule.Stage = ClockworkCultStage.NeedHeart;
                rule.RitualZones.Clear();

                cultist = em.SpawnEntity("MobHuman", coords);
                nonCultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(0.5f, 0)));
                otherBody = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(3, 0)));
                Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

                altar = em.SpawnEntity(AltarProtoId, coords);
                var altarComp = em.GetComponent<ClockworkAltarComponent>(altar);
                shard = em.SpawnEntity(ShardProtoId, coords);
                Assert.That(handsSys.TryPickupAnyHand(cultist, shard), Is.True);

                Assert.That(heartSys.TryCompleteSummonHeartWithShard(altar, shard, cultist), Is.False);
                Assert.That(em.IsQueuedForDeletion(shard), Is.False);
                var station = em.SpawnEntity(null, map.MapCoords);
                em.AddComponent<StationDataComponent>(station);
                server.System<StationSystem>().AddGridToStation(station, map.Grid);
                server.System<ClockworkCultRuleSystem>().RefreshRitualZones(rule);
                Assert.That(rule.RitualZones, Is.Not.Empty);
                var nonHuman = em.SpawnEntity("MobReptilian", coords);
                em.EnsureComponent<ClockworkCultistComponent>(nonHuman);
                var otherShard = em.SpawnEntity(ShardProtoId, coords);
                Assert.That(handsSys.TryPickupAnyHand(nonHuman, otherShard), Is.True);
            Assert.That(heartSys.CanSummonHeartOnAltar((altar, altarComp), otherShard, nonHuman), Is.True);
                Assert.That(em.IsQueuedForDeletion(otherShard), Is.False);
                em.DeleteEntity(nonHuman);

                // Стена 3×3 блокирует призыв.
                var wall = em.SpawnEntity("WallSolid", coords.Offset(new Vector2(1, 0)));
                Assert.That(heartSys.CanSummonHeartOnAltar((altar, altarComp), shard, cultist, quiet: true), Is.False);
                em.DeleteEntity(wall);

                // Решетка (Lattice) под алтарём или рядом тоже блокирует.
                var latticeCoords = coords.Offset(new Vector2(0, 1));
                var latticeTile = new Tile(tiles["Lattice"].TileId);
                mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp, latticeCoords), latticeTile);
                Assert.That(heartSys.CanSummonHeartOnAltar((altar, altarComp), shard, cultist, quiet: true), Is.False);
                ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, coords, 3);

                // Перепроверки EUI (дистанция, смена тела, открепление алтаря, потеря осколка/смерть).
                server.PlayerMan.SetAttachedEntity(pair.Player!, cultist);
                Assert.That(heartSys.TryRequestSummonHeartOnAltar((altar, altarComp), shard, cultist), Is.True);
                var disguise = server.System<DisguiseSystem>();
                Assert.That(disguise.TryDisguise(altar, "Chair"), Is.True);
                Assert.That(heartSys.HasOpenConfirmDialog(altar), Is.False);
                Assert.That(heartSys.CanSummonHeartOnAltar((altar, altarComp), shard, cultist, quiet: true), Is.False);
                Assert.That(disguise.TryRevealDisguise(altar), Is.True);

                Assert.That(heartSys.TryRequestSummonHeartOnAltar((altar, altarComp), shard, cultist), Is.True);
                var euiMoved = heartSys.GetOpenConfirmDialog(altar)!;
                xformSys.SetCoordinates(cultist, coords.Offset(new Vector2(4, 0)));
                euiMoved.HandleMessage(new ConfirmSummonHeartChoiceMessage(ConfirmSummonHeartUiButton.Confirm));
                Assert.That(heartSys.HasOpenConfirmDialog(altar), Is.False);
                Assert.That(rule.ActiveHeart, Is.Null);
                xformSys.SetCoordinates(cultist, coords);

                Assert.That(heartSys.TryRequestSummonHeartOnAltar((altar, altarComp), shard, cultist), Is.True);
                var euiDetached = heartSys.GetOpenConfirmDialog(altar)!;
                server.PlayerMan.SetAttachedEntity(pair.Player!, otherBody);
                euiDetached.HandleMessage(new ConfirmSummonHeartChoiceMessage(ConfirmSummonHeartUiButton.Confirm));
                Assert.That(heartSys.HasOpenConfirmDialog(altar), Is.False);
                server.PlayerMan.SetAttachedEntity(pair.Player!, cultist);

                Assert.That(heartSys.TryRequestSummonHeartOnAltar((altar, altarComp), shard, cultist), Is.True);
                var altarXform = em.GetComponent<TransformComponent>(altar);
                xformSys.Unanchor(altar, altarXform);
                Assert.That(heartSys.HasOpenConfirmDialog(altar), Is.False);
                xformSys.AnchorEntity((altar, altarXform));

                handsSys.TryDrop(cultist, shard);
                Assert.That(heartSys.CanSummonHeartOnAltar((altar, altarComp), shard, cultist, quiet: true), Is.False);
                Assert.That(handsSys.TryPickupAnyHand(cultist, shard), Is.True);

                Assert.That(heartSys.TryRequestSummonHeartOnAltar((altar, altarComp), shard, cultist), Is.True);
                var blocked = heartSys.GetOpenConfirmDialog(altar)!;
                var obstacle = em.SpawnEntity("WallSolid", coords.Offset(Vector2.UnitX));
                blocked.HandleMessage(new ConfirmSummonHeartChoiceMessage(ConfirmSummonHeartUiButton.Confirm));
                Assert.That(rule.ActiveHeart, Is.Null);
                Assert.That(em.IsQueuedForDeletion(shard), Is.False);
                em.DeleteEntity(obstacle);

                var furniture = new[]
                {
                    em.SpawnEntity("Table", coords.Offset(Vector2.UnitY)),
                    em.SpawnEntity("ComputerCrewMonitoring", coords.Offset(Vector2.UnitX)),
                    em.SpawnEntity("CrateGenericSteel", coords.Offset(-Vector2.UnitX)),
                    em.SpawnEntity("Crowbar", coords),
                };
                // Успешный призыв: выталкивает мобов, сбивает с ног не-культиста, спавнит 3 детали, блокирует 2-е Сердце.
                xformSys.SetCoordinates(cultist, coords);
                xformSys.SetCoordinates(nonCultist, coords.Offset(new Vector2(0.5f, 0)));
                Assert.That(heartSys.TryCompleteSummonHeartWithShard(altar, shard, cultist), Is.True);
                foreach (var obj in furniture)
                {
                    var xform = em.GetComponent<TransformComponent>(obj);
                    Assert.That(xform.Anchored, Is.False);
                    Assert.That(Vector2.Distance(xform.Coordinates.Position, coords.Position), Is.GreaterThanOrEqualTo(2f));
                    Assert.That(em.IsQueuedForDeletion(obj), Is.False);
                }
                Assert.That(em.EntityQuery<ClockworkPinpointerComponent>().Count(), Is.EqualTo(1));
                Assert.That(handsSys.EnumerateHeld(cultist).Any(uid => em.HasComponent<ClockworkPinpointerComponent>(uid)), Is.True);
                Assert.That(em.IsQueuedForDeletion(shard), Is.True);
                Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.BreakSeals));
                Assert.That(rule.ActiveHeart, Is.Not.Null);
                Assert.That(em.EntityQuery<ClockworkPartComponent>().Select(p => p.PartType).Distinct().Count(), Is.EqualTo(3));

                var cultistDelta = em.GetComponent<TransformComponent>(cultist).Coordinates.Position - coords.Position;
                var nonCultistDelta = em.GetComponent<TransformComponent>(nonCultist).Coordinates.Position - coords.Position;
                Assert.That(MathF.Max(MathF.Abs(cultistDelta.X), MathF.Abs(cultistDelta.Y)), Is.GreaterThanOrEqualTo(1.5f));
                Assert.That(MathF.Max(MathF.Abs(nonCultistDelta.X), MathF.Abs(nonCultistDelta.Y)), Is.GreaterThanOrEqualTo(1.5f));
                var standing = server.System<StandingStateSystem>();
                Assert.That(standing.IsDown(nonCultist), Is.True);
                Assert.That(standing.IsDown(cultist), Is.False);

                rule.Stage = ClockworkCultStage.NeedHeart;
                var secondAltar = em.SpawnEntity(AltarProtoId, coords);
                var secondShard = em.SpawnEntity(ShardProtoId, coords);
                Assert.That(heartSys.CanSummonHeartOnAltar((secondAltar, em.GetComponent<ClockworkAltarComponent>(secondAltar)),
                    secondShard, cultist, quiet: true), Is.False);
                em.DeleteEntity(secondAltar);
                em.DeleteEntity(secondShard);
                rule.Stage = ClockworkCultStage.BreakSeals;

                // Фатальный урон Сердцу -> откат в NeedHeart и очистка деталей.
                damageSys.TryChangeDamage(rule.ActiveHeart!.Value,
                    new DamageSpecifier { DamageDict = { ["Blunt"] = 5000 } }, ignoreResistances: true);
            });

            await pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
            {
                Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedHeart));
                Assert.That(rule.ActiveHeart, Is.Null);
                Assert.That(rule.RemainingSeals, Is.EqualTo(3));
                Assert.That(em.EntityQuery<ClockworkPartComponent>().Any(), Is.False);

                // Удаление через QueueDeleteEntity для Сердца и Ковчега также откатывает состояние.
                var heart = em.SpawnEntity(HeartProtoId, coords);
                rule.Stage = ClockworkCultStage.BreakSeals;
                rule.ActiveHeart = heart;
                em.QueueDeleteEntity(heart);
            });

            await pair.RunTicksSync(2);

            await server.WaitAssertion(() =>
            {
                Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedHeart));
                Assert.That(rule.ActiveHeart, Is.Null);

                var ark = em.SpawnEntity("SunriseArkOfClockworkJusticar", coords);
                rule.Stage = ClockworkCultStage.SummoningArk;
                rule.ActiveArk = ark;
                em.QueueDeleteEntity(ark);
            });

            await pair.RunTicksSync(2);

            await server.WaitAssertion(() =>
            {
                Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedHeart));
                Assert.That(rule.ActiveArk, Is.Null);
                Assert.That(rule.RemainingSeals, Is.EqualTo(3));
                em.DeleteEntity(ruleEnt);
            });
        }
        finally
        {
            await server.WaitPost(() =>
                server.PlayerMan.SetAttachedEntity(pair.Player!,
                    originalAttached is { } orig && em.EntityExists(orig) ? orig : null));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет защиту деталей (анти-гриферство, возврат из космоса), порядок установки, запуск Ковчега и циклы пинпоинтера.
    /// </summary>
    [Test]
    public async Task CelestialPartsProtectionDeliveryAndPinpointerTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var pullingSys = server.System<PullingSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var dmgSys = server.System<DamageableSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        var other = await pair.CreateTestMap();
        var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);

        EntityUid ruleEnt = default, pointer = default, dial = default, upper = default, lower = default;
        EntityUid cultist = default, nonCultist = default;
        ClockworkCultRuleComponent rule = default!;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, coords, 3);
            ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, coords.Offset(new Vector2(30, 0)), 2);
            var station = em.SpawnEntity(null, map.MapCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            ClockworkTestSetup.EnsureFloor(mapSys, tiles, other.Grid, other.GridCoords, 3);
            server.System<StationSystem>().AddGridToStation(station, other.Grid);

            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
            rule.Stage = ClockworkCultStage.NeedHeart;
            rule.RitualZones.Clear();
            rule.RitualZones.Add(("Рядом", coords));
            rule.RitualZones.Add(("Другая карта", other.GridCoords));
            rule.RitualZones.Add(("Восток", coords.Offset(new Vector2(30, 0))));
            rule.ClockworkPower = 0;

            cultist = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            // Пинпоинтер в NeedHeart перебирает зоны на текущей карте (пропуская другую карту).
            pointer = em.SpawnEntity("SunriseClockworkPinpointer", coords);
            em.EventBus.RaiseLocalEvent(pointer, new ActivateInWorldEvent(cultist, pointer, true));
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var pin = em.GetComponent<PinpointerComponent>(pointer);
            Assert.That(pin.IsActive, Is.True);
            Assert.That(pin.TargetName, Is.EqualTo("Рядом"));
            em.EventBus.RaiseLocalEvent(pointer, new ActivateInWorldEvent(cultist, pointer, true));
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var pin = em.GetComponent<PinpointerComponent>(pointer);
            Assert.That(pin.TargetName, Is.EqualTo("Восток"));
            Assert.That(pin.DistanceToTarget, Is.EqualTo(Distance.Far));

            // Призыв Сердца и сбор деталей.
            var altar = em.SpawnEntity(AltarProtoId, coords);
            var shard = em.SpawnEntity(ShardProtoId, coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, shard), Is.True);
            var occupied = em.SpawnEntity("Crowbar", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, occupied), Is.True);
            Assert.That(server.System<ClockworkItemEnchantSystem>().TryApplyEnchant(shard, "ClockworkEnchantShardEmp", cultist), Is.True);
            Assert.That(heartSys.TryCompleteSummonHeartWithShard(altar, shard, cultist), Is.True);
            var pointers = em.EntityQueryEnumerator<ClockworkPinpointerComponent>();
            var extras = new List<EntityUid>();
            while (pointers.MoveNext(out var uid, out _))
            {
                if (uid != pointer)
                    extras.Add(uid);
            }
            Assert.That(em.GetComponent<TransformComponent>(extras.Single()).Coordinates,
                Is.EqualTo(em.GetComponent<TransformComponent>(cultist).Coordinates));
            Assert.That(handsSys.TryDrop(cultist, occupied), Is.True);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var heartUid = rule.ActiveHeart!.Value;
            var heartComp = em.GetComponent<HeartOfRatvarComponent>(heartUid);
            var delivery = coords.Offset(new Vector2(2, 0));
            var pin = em.GetComponent<PinpointerComponent>(pointer);

            var partQuery = em.EntityQueryEnumerator<ClockworkPartComponent>();
            while (partQuery.MoveNext(out var uid, out var part))
            {
                var partCoords = em.GetComponent<TransformComponent>(uid).Coordinates;
                Assert.That(partCoords.EntityId, Is.EqualTo(map.Grid.Owner));
                Assert.That(Vector2.Distance(partCoords.Position, coords.Position), Is.InRange(2f, 4.3f));
                xformSys.SetCoordinates(uid, delivery);
                if (part.PartType == ClockworkPartType.Dial) dial = uid;
                else if (part.PartType == ClockworkPartType.Upper) upper = uid;
                else if (part.PartType == ClockworkPartType.Lower) lower = uid;
            }

            // Не-культист получает ожог при подборе или попытке тащить, а контейнеры (ящик/рюкзак/Bin/Disposal) защищены.
            nonCultist = em.SpawnEntity("MobHuman", delivery);
            xformSys.SetCoordinates(cultist, delivery);
            var victim = (nonCultist, em.GetComponent<DamageableComponent>(nonCultist));
            var dmgBefore = dmgSys.GetPositiveDamage(victim).GetTotal();
            Assert.That(handsSys.CanPickupAnyHand(nonCultist, upper), Is.False);
            Assert.That(dmgSys.GetPositiveDamage(victim).GetTotal(), Is.EqualTo(dmgBefore));
            Assert.That(handsSys.TryPickupAnyHand(nonCultist, upper), Is.False);
            Assert.That(dmgSys.GetPositiveDamage(victim).GetTotal(), Is.GreaterThan(dmgBefore));
            Assert.That(handsSys.IsHolding(nonCultist, upper), Is.False);

            Assert.That(pullingSys.TryStartPull(nonCultist, dial), Is.False);
            Assert.That(pullingSys.TryStartPull(cultist, dial), Is.True);
            pullingSys.TryStopPull(dial, em.GetComponent<PullableComponent>(dial), cultist);

            var crate = em.SpawnEntity("CrateGenericSteel", delivery);
            var entityStorage = server.System<EntityStorageSystem>();
            var crateStorage = em.GetComponent<EntityStorageComponent>(crate);
            Assert.That(entityStorage.TryOpenStorage(nonCultist, crate), Is.True);
            Assert.That(entityStorage.TryCloseStorage(crate, nonCultist), Is.True);
            Assert.That(crateStorage.Contents.Contains(upper), Is.False);

            var paperBin = em.SpawnEntity("PaperBin", coords.Offset(new Vector2(-1, 0)));
            Assert.That(server.System<BinSystem>().TryInsertIntoBin(paperBin, upper), Is.False);

            var disposal = em.SpawnEntity("DisposalUnit", coords.Offset(new Vector2(0, 1)));
            var canDropEv = new CanDropTargetEvent(nonCultist, lower);
            em.EventBus.RaiseLocalEvent(disposal, ref canDropEv);
            Assert.That(canDropEv.CanDrop, Is.False);

            // Пустая клетка внутри грида считается потерей. На целом полу деталь остаётся в руке.
            var hole = mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp, coords) + new Vector2i(2, 1);
            mapSys.SetTile(map.Grid, hole, Tile.Empty);
            xformSys.SetCoordinates(lower, mapSys.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, hole));
            Assert.That(handsSys.TryPickupAnyHand(cultist, upper), Is.True);
            heartSys.CheckPartsStationBounds();
            Assert.That(handsSys.IsHolding(cultist, upper), Is.True);
            Assert.That(mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp,
                em.GetComponent<TransformComponent>(lower).Coordinates), Is.Not.EqualTo(hole));

            // CheckPartsStationBounds возвращает деталь из космоса (даже в руке носителя).
            xformSys.SetMapCoordinates(lower, new MapCoordinates(new Vector2(500, 500), map.MapId));
            Assert.That(em.GetComponent<TransformComponent>(lower).GridUid, Is.Null);
            xformSys.SetMapCoordinates(cultist, new MapCoordinates(new Vector2(500, 500), map.MapId));
            heartSys.CheckPartsStationBounds();
            Assert.That(em.GetComponent<TransformComponent>(lower).GridUid, Is.EqualTo(map.Grid.Owner));
            Assert.That(em.GetComponent<TransformComponent>(upper).GridUid, Is.EqualTo(map.Grid.Owner));
            xformSys.SetCoordinates(cultist, coords);

            // Пинпоинтер в BreakSeals переключается по деталям Dial -> Upper -> Lower.
            var clockPin = em.GetComponent<ClockworkPinpointerComponent>(pointer);
            Assert.That(server.System<ClockworkPinpointerSystem>().TryCyclePinpointerMode((pointer, clockPin), cultist), Is.True);
            Assert.That(clockPin.TargetMode, Is.EqualTo(ClockworkPartType.Dial));
            Assert.That(pin.Target, Is.EqualTo(dial));

            // Порядок установки: Upper до Dial запрещён; установка всех 3 -> NeedsSummoning; активация Ковчега требует энергию.
            var dialComp = em.GetComponent<ClockworkPartComponent>(dial);
            var upperComp = em.GetComponent<ClockworkPartComponent>(upper);
            var lowerComp = em.GetComponent<ClockworkPartComponent>(lower);
            Assert.That(heartSys.CanStartInstallPart((heartUid, heartComp), (upper, upperComp), cultist, quiet: true), Is.False);
            Assert.That(heartSys.TryCompleteInstallPart((heartUid, heartComp), (dial, dialComp), cultist), Is.True);
            Assert.That(heartSys.TryCompleteInstallPart((heartUid, heartComp), (upper, upperComp), cultist), Is.True);
            Assert.That(heartSys.TryCompleteInstallPart((heartUid, heartComp), (lower, lowerComp), cultist), Is.True);
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedsSummoning));

            var arkShard = em.SpawnEntity(ShardProtoId, coords);
            Assert.That(heartSys.CanActivateArkWithShard((heartUid, heartComp), arkShard, cultist, quiet: true), Is.False);
            rule.ClockworkPower = 250;
            Assert.That(heartSys.TryActivateArkWithShard((heartUid, heartComp), arkShard, cultist), Is.False);
            Assert.That(rule.ClockworkPower, Is.EqualTo(250));
            Assert.That(handsSys.TryPickupAnyHand(cultist, arkShard), Is.True);
            Assert.That(server.System<ClockworkItemEnchantSystem>().TryApplyEnchant(arkShard, "ClockworkEnchantShardEmp", cultist), Is.True);
            Assert.That(heartSys.TryActivateArkWithShard((heartUid, heartComp), arkShard, cultist), Is.True);
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.SummoningArk));
            Assert.That(rule.ActiveArk, Is.Not.Null);

            // На стадии DemandsPower пинпоинтер неактивен.
            rule.Stage = ClockworkCultStage.DemandsPower;
            xformSys.SetCoordinates(pointer, other.GridCoords);
            em.EventBus.RaiseLocalEvent(pointer, new ActivateInWorldEvent(cultist, pointer, true));
            Assert.That(pin.IsActive, Is.False);

            em.DeleteEntity(ruleEnt);
            em.DeleteEntity(map.MapUid);
            em.DeleteEntity(other.MapUid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет базовый импульс Сердца (конверсия/починка мехов и броня), а также чары Сердца (EMP, Stun, перегрев).
    /// </summary>
    [Test]
    public async Task HeartPulsesAndEnchantsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var vehicle = server.System<VehicleSystem>();
        var damageSys = server.System<DamageableSystem>();
        var invSys = server.System<InventorySystem>();
        var powerCellSys = server.System<PowerCellSystem>();
        var batterySys = server.System<SharedBatterySystem>();
        var statusSys = server.System<StatusEffectsSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid ruleEnt = default, heartUid = default, mech = default, secondMech = default, pilot = default, honker = default, borg = default;
        EntityUid cultist = default, enemy = default, enemyHeadset = default, cultistHeadset = default, chaplainHeadset = default, apc = default, light = default;
        float initialDamage = 0, maxIntegrity = 0;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, coords, 3);
            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEnt);

            cultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 0)));
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);
            cultistHeadset = em.SpawnEntity("ClothingHeadsetService", coords);
            Assert.That(invSys.TryEquip(cultist, cultist, cultistHeadset, "ears", silent: true, force: true), Is.True);

            enemy = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(-1, 0)));
            enemyHeadset = em.SpawnEntity("ClothingHeadsetService", coords);
            Assert.That(invSys.TryEquip(enemy, enemy, enemyHeadset, "ears", silent: true, force: true), Is.True);

            var chaplain = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(0, 1)));
            em.EnsureComponent<BibleUserComponent>(chaplain);
            chaplainHeadset = em.SpawnEntity("ClothingHeadsetService", coords);
            Assert.That(invSys.TryEquip(chaplain, chaplain, chaplainHeadset, "ears", silent: true, force: true), Is.True);

            borg = em.SpawnEntity("PlayerBorgBattery", coords.Offset(new Vector2(0, -1)));
            apc = em.SpawnEntity("APCBasic", coords.Offset(new Vector2(2, 0)));
            light = em.SpawnEntity("PoweredFloorlight", coords.Offset(new Vector2(-2, 0)));

            mech = em.SpawnEntity("MechRipley", coords);
            honker = em.SpawnEntity("MechHonker", coords);
            pilot = em.SpawnEntity("MobHuman", coords);
            Assert.That(vehicle.TryEnter(mech, pilot), Is.True);
            var mechComp = em.GetComponent<MechComponent>(mech);
            maxIntegrity = mechComp.MaxIntegrity.Float();
            initialDamage = maxIntegrity * 0.75f;
            damageSys.SetDamage(mech, new DamageSpecifier { DamageDict = { ["Blunt"] = initialDamage } });

            heartUid = em.SpawnEntity(HeartProtoId, coords);
            var heart = em.GetComponent<HeartOfRatvarComponent>(heartUid);
            heart.CurseDial = false;
            heart.PulseInterval = TimeSpan.FromSeconds(10);
            heart.NextPulse = TimeSpan.Zero;
        });

        EntityUid firstHeartbeatWave = default;
        // 1-й базовый импульс: конверсия борга и меха (без лечения), высадка пилота, Honker резистит.
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ClockworkCultistComponent>(borg), Is.True);
            Assert.That(em.HasComponent<ClockworkMechComponent>(mech), Is.True);
            Assert.That(em.HasComponent<ClockworkMechComponent>(honker), Is.False);
            Assert.That(vehicle.TryGetOperator(mech, out _), Is.False);
            Assert.That(damageSys.GetPositiveDamage((mech, em.GetComponent<DamageableComponent>(mech))).GetTotal().Float(), Is.EqualTo(initialDamage).Within(0.01f));

            var waves = GetShockWaves(em, "SunriseClockworkHeartShockWave");
            Assert.That(waves, Has.Length.EqualTo(1));
            firstHeartbeatWave = waves[0];

            // Аддитивная броня конвертированного меха и сохранение лечения.
            var normalMech = em.SpawnEntity("MechRipley", coords);
            var hit = new DamageSpecifier { DamageDict = { ["Piercing"] = 100 } };
            var normalHit = damageSys.ChangeDamage(normalMech, hit, ignoreVariance: true, ignoreGlobalModifiers: true);
            var convertedHit = damageSys.ChangeDamage(mech, hit, ignoreVariance: true, ignoreGlobalModifiers: true);
            Assert.That(convertedHit.DamageDict["Piercing"].Float(), Is.LessThan(normalHit.DamageDict["Piercing"].Float()));
            em.DeleteEntity(normalMech);

            // Очередной импульс чинит мех.
            damageSys.SetDamage(mech, new DamageSpecifier { DamageDict = { ["Blunt"] = initialDamage } });
            var heart = em.GetComponent<HeartOfRatvarComponent>(heartUid);
            if (heart.PulseAudioStream is { } stream)
                em.QueueDeleteEntity(stream);
            heart.NextPulse = TimeSpan.Zero;
        });

        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(damageSys.GetPositiveDamage((mech, em.GetComponent<DamageableComponent>(mech))).GetTotal().Float(), Is.LessThan(initialDamage));

            Assert.That(GetShockWaves(em, "SunriseClockworkHeartShockWave").Where(uid => uid != firstHeartbeatWave),
                Has.Exactly(1).Items);
            Assert.That(GetShockWaves(em, em.GetComponent<HeartOfRatvarComponent>(heartUid).PulseEffectPrototype.Id),
                Has.Length.EqualTo(1));

            // Зачарованный импульс НЕ конвертирует новых мехов; проверяем EMP на необращённом борге.
            secondMech = em.SpawnEntity("MechRipley", coords);
            var enemyBorg = em.SpawnEntity("PlayerBorgBattery", coords.Offset(new Vector2(0, -1)));
            var heart = em.GetComponent<HeartOfRatvarComponent>(heartUid);
            Assert.That(enchantSys.TryApplyEnchant(heartUid, heart.EmpEnchantId, cultist), Is.True);
            heart.NextPulse = TimeSpan.Zero;
            borg = enemyBorg;
        });

        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ClockworkMechComponent>(secondMech), Is.False);
            em.DeleteEntity(secondMech);
            Assert.That(em.HasComponent<EmpDisabledComponent>(enemyHeadset), Is.True);
            Assert.That(powerCellSys.TryGetBatteryFromSlot(borg, out var borgBat), Is.True);
            var charge = batterySys.GetCharge(borgBat!.Value.Owner);
            Assert.That(charge.Charge, Is.LessThan(charge.MaxCharge));
            Assert.That(em.HasComponent<EmpDisabledComponent>(cultistHeadset), Is.False);
            Assert.That(em.HasComponent<EmpDisabledComponent>(chaplainHeadset), Is.False);
            Assert.That(em.HasComponent<EmpDisabledComponent>(apc), Is.False);
            Assert.That(em.HasComponent<EmpDisabledComponent>(light), Is.False);

            // Сбрасываем перегрев и проверяем Stun-пульс + цикл перегрева.
            var heart = em.GetComponent<HeartOfRatvarComponent>(heartUid);
            heart.Overheated = false;
            Assert.That(enchantSys.TryApplyEnchant(heartUid, heart.StunEnchantId, cultist), Is.True);
            heart.NextPulse = TimeSpan.Zero;
        });

        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            var heart = em.GetComponent<HeartOfRatvarComponent>(heartUid);
            Assert.That(statusSys.TryEffectsWithComp<MutedStatusEffectComponent>(enemy, out _), Is.True);
            Assert.That(statusSys.TryEffectsWithComp<MutedStatusEffectComponent>(cultist, out _), Is.False);
            Assert.That(em.HasComponent<ActiveItemEnchantComponent>(heartUid), Is.False);
            Assert.That(heart.Overheated, Is.True);
            heart.NextPulse = TimeSpan.Zero;
        });

        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            var heart = em.GetComponent<HeartOfRatvarComponent>(heartUid);
            Assert.That(heart.Overheated, Is.False);
            heart.NextPulse = TimeSpan.Zero;
            em.QueueDeleteEntity(heartUid);
        });

        await pair.RunSeconds(0.6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(heartUid), Is.False);
            Assert.That(GetShockWaves(em, "SunriseClockworkHeartShockWave"), Is.Empty);
            em.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ArkHealingPulseRangeAndInterval()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var damage = server.System<DamageableSystem>();
        EntityUid inside = default, outside = default;
        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 10);
            var uid = em.SpawnEntity("SunriseArkOfClockworkJusticar", map.GridCoords);
            var ark = em.GetComponent<ArkOfClockworkJusticarComponent>(uid);
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            ark.CountdownEnd = now + ark.CountdownDuration;
            ark.NextPulse = now + ark.PulseInterval;
            Assert.That(ark.PulseInterval, Is.EqualTo(TimeSpan.FromSeconds(5)));
            Assert.That(ark.PulseRange, Is.EqualTo(8f));
        });

        // Создаём цели перед импульсом, чтобы вакуум тестовой карты не изменил урон за пять секунд.
        await pair.RunSeconds(4.8f);
        await server.WaitPost(() =>
        {
            inside = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(7, 0)));
            outside = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(10, 0)));
            foreach (var target in new[] { inside, outside })
            {
                em.EnsureComponent<ClockworkCultistComponent>(target);
                damage.SetDamage(target, new DamageSpecifier { DamageDict = { ["Blunt"] = 25, ["Heat"] = 25 } });
            }
        });

        float Remaining(EntityUid uid)
        {
            var types = damage.GetPositiveDamage((uid, em.GetComponent<DamageableComponent>(uid))).DamageDict;
            return (types["Blunt"] + types["Heat"]).Float();
        }

        await server.WaitAssertion(() => Assert.That(Remaining(inside), Is.EqualTo(50f)));
        await pair.RunSeconds(0.35f);
        var healed = 0f;
        await server.WaitAssertion(() =>
        {
            healed = Remaining(outside) - Remaining(inside);
            Assert.That(healed, Is.InRange(10f, 35f));
            Assert.That(Remaining(outside), Is.GreaterThanOrEqualTo(50f));
        });
        TestContext.Out.WriteLine($"Ark healing per pulse: {healed}");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EighthHeartPulseAndRepairBudget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var damage = server.System<DamageableSystem>();
        EntityUid uid = default;
        await server.WaitPost(() =>
        {
            uid = em.SpawnEntity(HeartProtoId, map.GridCoords);
            var heart = em.GetComponent<HeartOfRatvarComponent>(uid);
            heart.CurseDial = false;
            damage.SetDamage(uid, new DamageSpecifier { DamageDict = { ["Blunt"] = 250, ["Heat"] = 250 } });
        });

        for (var i = 1; i <= 8; i++)
        {
            await server.WaitAssertion(() =>
            {
                var heart = em.GetComponent<HeartOfRatvarComponent>(uid);
                Assert.That(heart.CaptureRange, Is.EqualTo(3 + 2 * (i - 1)));
                heart.NextPulse = TimeSpan.Zero;
            });
            await pair.RunTicksSync(2);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.GetComponent<HeartOfRatvarComponent>(uid).PulseCount, Is.EqualTo(i));
                var remaining = damage.GetPositiveDamage((uid, em.GetComponent<DamageableComponent>(uid))).GetTotal();
                Assert.That(remaining.Float(), Is.EqualTo(i == 1 ? 200f : 0f));
            });
        }
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет разбор внутренних стен Ковчегом (с защитой внешней обшивки и неразрушимых стен), срыв при разрушении и повторный призыв.
    /// </summary>
    [Test]
    public async Task ArkWallDismantleAndDisruptionRollbackTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var damageSys = server.System<DamageableSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var retryCoords = coords.Offset(new Vector2(6, 0));

        EntityUid ruleEnt = default, arkUid = default, cultist = default;
        EntityUid nearWall = default, exteriorWall = default, farWall = default, indestructibleWall = default;
        ClockworkCultRuleComponent rule = default!;
        EntityUid table = default, computer = default;
        int initialPower = 0;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, coords, 8);
            var centerTile = mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp, coords);
            mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, centerTile + new Vector2i(0, 3), Tile.Empty);
            var station = em.SpawnEntity(null, map.MapCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);

            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
            rule.Stage = ClockworkCultStage.NeedsSummoning;
            rule.RitualZones.Clear();
            rule.RitualZones.Add(("TestZone", retryCoords));
            rule.ClockworkPower = 100;
            initialPower = rule.ClockworkPower;

            cultist = em.SpawnEntity("MobHuman", retryCoords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            nearWall = em.SpawnEntity("WallSolid", coords.Offset(new Vector2(2, 0)));
            exteriorWall = em.SpawnEntity("WallSolid", coords.Offset(new Vector2(0, 2)));
            farWall = em.SpawnEntity("WallSolid", coords.Offset(new Vector2(3, 0)));
            indestructibleWall = em.SpawnEntity("WallPlastitaniumIndestructible", coords.Offset(new Vector2(-1, 0)));

            table = em.SpawnEntity("Table", coords.Offset(new Vector2(0, -2)));
            computer = em.SpawnEntity("ComputerCrewMonitoring", coords.Offset(new Vector2(-2, 0)));
            var heartUid = em.SpawnEntity(HeartProtoId, coords);
            var heartComp = em.GetComponent<HeartOfRatvarComponent>(heartUid);
            heartSys.TransformHeartToArk((heartUid, heartComp, em.GetComponent<TransformComponent>(heartUid)));
            arkUid = rule.ActiveArk!.Value;
        });

        await pair.RunSeconds(1.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ClockworkPower, Is.GreaterThan(initialPower));
            var nearWallIntact = em.EntityExists(nearWall) && em.HasComponent<WallComponent>(nearWall);
            Assert.That(nearWallIntact, Is.False);
            Assert.That(em.EntityExists(exteriorWall), Is.False);
            var exit = mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp, coords) + new Vector2i(2, 0);
            Assert.That(server.System<ClockworkCultRuleSystem>().IsFreeRitualTile(map.Grid.Owner, map.Grid.Comp, exit), Is.True);
            Assert.That(em.EntityExists(table), Is.True);
            Assert.That(em.EntityExists(computer), Is.True);
            Assert.That(em.EntityExists(farWall) && em.HasComponent<WallComponent>(farWall), Is.True);
            Assert.That(em.EntityExists(indestructibleWall) && em.HasComponent<WallComponent>(indestructibleWall), Is.True);

            var arkComp = em.GetComponent<ArkOfClockworkJusticarComponent>(arkUid);
            arkComp.StageAudioStream = em.SpawnEntity(null, coords);

            var fatalDamage = new DamageSpecifier { DamageDict = { ["Blunt"] = 5000 } };
            damageSys.TryChangeDamage(arkUid, fatalDamage, ignoreResistances: true);

            Assert.That(em.EntityExists(arkUid), Is.True);
            Assert.That(arkComp.Disrupting, Is.True);
            Assert.That(arkComp.StageAudioStream, Is.Null);
            var firstExplosion = arkComp.DisruptionExplosionTime;
            damageSys.TryChangeDamage(arkUid, fatalDamage, ignoreResistances: true);
            Assert.That(arkComp.DisruptionExplosionTime, Is.EqualTo(firstExplosion));
        });

        // Ускоряем взрыв срыва в тесте, чтобы не ждать 2.7с.
        EntityUid[] existingWaves = [];
        await server.WaitPost(() =>
        {
            existingWaves = GetShockWaves(em, "SunriseClockworkHeartShockWave");
            var ark = em.GetComponent<ArkOfClockworkJusticarComponent>(arkUid);
            ark.DisruptionExplosionTime = server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromSeconds(0.15);
            ark.NextPulse = TimeSpan.Zero;
        });
        await pair.RunSeconds(0.25f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(arkUid), Is.False);
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedHeart));
            Assert.That(rule.ActiveArk, Is.Null);
            Assert.That(GetShockWaves(em, "SunriseClockworkHeartShockWave").Except(existingWaves), Is.Empty);
            Assert.That(GetShockWaves(em, "SunriseClockworkAwakeningShockWave"), Is.Empty);
            Assert.That(rule.RitualZones, Has.Count.EqualTo(1));

            ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, retryCoords, 1);
            xformSys.SetCoordinates(cultist, retryCoords);
            var newAltar = em.SpawnEntity(AltarProtoId, retryCoords);
            var altarXform = em.GetComponent<TransformComponent>(newAltar);
            if (!altarXform.Anchored)
                xformSys.AnchorEntity((newAltar, altarXform));
            var newShard = em.SpawnEntity(ShardProtoId, retryCoords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, newShard), Is.True);
            Assert.That(heartSys.TryCompleteSummonHeartWithShard(newAltar, newShard, cultist), Is.True);
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.BreakSeals));
            Assert.That(rule.ActiveHeart, Is.Not.Null);
            em.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// От старта правила до рестарта раунда с потерей первого Сердца после снятия всех печатей.
    /// </summary>
    [Test]
    public async Task ArkBreachRatvarAwakeningAndApocalypseTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var heartSys = server.System<HeartOfRatvarSystem>();
        var damageSys = server.System<DamageableSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var config = server.ResolveDependency<IConfigurationManager>();
        var map = await pair.CreateTestMap();
        var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
        var hands = server.System<SharedHandsSystem>();
        var transform = server.System<SharedTransformSystem>();
        var rules = server.System<ClockworkCultRuleSystem>();
        EntityUid pointer = default;

        EntityUid ruleEnt = default, arkUid = default, cultist = default, stationUid = default, ratvarUid = default;
        EntityCoordinates awakeningCoords = default;
        EntityUid nearHeathen = default, farHeathen = default, auraBorg = default, auraMouse = default, auraIan = default, existingClik = default;
        ClockworkCultRuleComponent rule = default!;

        var originalLobby = false;
        var originalRestart = 0f;
        await server.WaitPost(() =>
        {
            originalLobby = config.GetCVar(CCVars.GameLobbyEnabled);
            originalRestart = config.GetCVar(CCVars.RoundRestartTime);
        });

        try
        {
            await server.WaitPost(() =>
            {
                config.SetCVar(CCVars.GameLobbyEnabled, true);
                config.SetCVar(CCVars.RoundRestartTime, 0.5f);
                ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, coords, 8, floorId: "FloorSteel");

                stationUid = em.SpawnEntity("DevStation", MapCoordinates.Nullspace);
                server.System<StationSystem>().AddGridToStation(stationUid, map.Grid);
                ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
                ticker.StartGameRule(ruleEnt);
                rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
                rules.InitializeGoals(rule);
                rule.BeaconGoal = 1;
                rule.CultistsGoal = 1;
                em.SpawnEntity("SunriseHeraldsBeacon", coords.Offset(new Vector2(6, 0)));
                rule.ApocalypseStage1Delay = 0.25f;
                rule.ApocalypseDeltaDelay = 0.45f;
                rule.ApocalypseClimaxDelay = 0.7f;
                rule.ApocalypseClimaxDuration = 0.8f;
                rule.ApocalypseClimaxWaveOffset = 0.1f;
                rule.ApocalypseClimaxFlashOffset = 0.45f;

                cultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(2, 0)));
                var minds = server.System<SharedMindSystem>();
                minds.TransferTo(minds.CreateMind(null, "Служитель"), cultist);
                Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);
                rules.AdjustClockworkPower(rule.PowerGoal, rule);
                rules.CheckStageProgression(rule);
                Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedHeart));
                var paid = rule.ClockworkPower;
                rules.CheckStageProgression(rule);
                Assert.That(rule.ClockworkPower, Is.EqualTo(paid));
            });

            for (var attempt = 0; attempt < 2; attempt++)
            {
                await server.WaitAssertion(() =>
                {
                    transform.SetCoordinates(cultist, coords);
                    var altar = em.SpawnEntity(AltarProtoId, coords);
                    var shard = em.SpawnEntity(ShardProtoId, coords);
                    Assert.That(hands.TryPickupAnyHand(cultist, shard), Is.True);
                    Assert.That(heartSys.TryCompleteSummonHeartWithShard(altar, shard, cultist), Is.True);
                    Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.BreakSeals));
                    pointer = hands.EnumerateHeld(cultist).Single(uid => em.HasComponent<ClockworkPinpointerComponent>(uid));
                    em.EventBus.RaiseLocalEvent(pointer, new ActivateInWorldEvent(cultist, pointer, true));
                    Assert.That(em.GetComponent<PinpointerComponent>(pointer).IsActive, Is.True);
                    hands.TryDrop(cultist, pointer);
                });
                await pair.RunTicksSync(3);
                await server.WaitAssertion(() =>
                {
                    var heart = rule.ActiveHeart!.Value;
                    var comp = em.GetComponent<HeartOfRatvarComponent>(heart);
                    var parts = new Dictionary<ClockworkPartType, Entity<ClockworkPartComponent>>();
                    var query = em.EntityQueryEnumerator<ClockworkPartComponent>();
                    while (query.MoveNext(out var uid, out var part))
                        parts.Add(part.PartType, (uid, part));

                    var delivery = coords.Offset(Vector2.UnitX);
                    transform.SetCoordinates(cultist, delivery);
                    foreach (var type in new[] { ClockworkPartType.Dial, ClockworkPartType.Upper, ClockworkPartType.Lower })
                    {
                        var part = parts[type];
                        transform.SetCoordinates(part.Owner, delivery);
                        Assert.That(heartSys.TryCompleteInstallPart((heart, comp), part, cultist), Is.True);
                        Assert.That(heartSys.TryCompleteInstallPart((heart, comp), part, cultist), Is.False);
                    }
                    Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedsSummoning));
                    if (attempt == 0)
                        em.QueueDeleteEntity(heart);
                });
                await pair.RunTicksSync(3);
                await server.WaitAssertion(() =>
                {
                    Assert.That(em.EntityQuery<ClockworkPartComponent>().Any(), Is.False);
                    var pin = em.GetComponent<PinpointerComponent>(pointer);
                    Assert.That(pin.IsActive, Is.False);
                    Assert.That(pin.Target, Is.Null);
                    if (attempt == 0)
                    {
                        Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedHeart));
                        Assert.That(rule.RemainingSeals, Is.EqualTo(3));
                        Assert.That(rule.ActiveHeart, Is.Null);
                    }
                });
            }

            await server.WaitAssertion(() =>
            {
                var heartUid = rule.ActiveHeart!.Value;
                var heartComp = em.GetComponent<HeartOfRatvarComponent>(heartUid);
                rules.AdjustClockworkPower(heartComp.SummonArkPowerCost, rule);
                var shard = em.SpawnEntity(ShardProtoId, coords);
                Assert.That(hands.TryPickupAnyHand(cultist, shard), Is.True);
                Assert.That(heartSys.TryActivateArkWithShard((heartUid, heartComp), shard, cultist), Is.True);
                Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.SummoningArk));
                arkUid = rule.ActiveArk!.Value;

                var arkComp = em.GetComponent<ArkOfClockworkJusticarComponent>(arkUid);
                arkComp.CountdownDuration = TimeSpan.FromSeconds(0.4);
                arkComp.CountdownEnd = timing.CurTime + arkComp.CountdownDuration;
                arkComp.PulseInterval = TimeSpan.FromSeconds(0.2);
                arkComp.NextPulse = timing.CurTime + TimeSpan.FromSeconds(0.1);
                arkComp.BreachDuration = TimeSpan.FromSeconds(0.5);
                arkComp.SpawnEffectLeadTime = TimeSpan.FromSeconds(0.45);
            });

            await pair.RunSeconds(0.55f);

            // Фаза прорыва: Ковчег неуязвим и заспавнен эффект появления.
            await server.WaitPost(() =>
            {
                var fatal = new DamageSpecifier { DamageDict = { ["Blunt"] = 5000 } };
                damageSys.TryChangeDamage(arkUid, fatal, ignoreResistances: true);
            });

            await server.WaitAssertion(() =>
            {
                var arkComp = em.GetComponent<ArkOfClockworkJusticarComponent>(arkUid);
                Assert.That(arkComp.Breaching, Is.True);
                Assert.That(arkComp.Disrupting, Is.False);
                Assert.That(arkComp.SpawnEffectSpawned, Is.True);
                awakeningCoords = em.GetComponent<TransformComponent>(arkUid).Coordinates;
                Assert.That(GetShockWaves(em, "SunriseClockworkHeartShockWave"), Is.Empty);
                Assert.That(GetShockWaves(em, "SunriseClockworkAwakeningShockWave"), Is.Empty);
            });

            await pair.RunSeconds(0.5f);

            // Ратвар пробудился; спавним цели для проверки его ауры.
            await server.WaitPost(() =>
            {
                Assert.That(em.EntityExists(arkUid), Is.False);
                Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.HasRisen));
                Assert.That(rule.ApocalypseActive, Is.True);
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));

                var ratvarQuery = em.EntityQueryEnumerator<RatvarJusticiarComponent, MetaDataComponent>();
                Assert.That(ratvarQuery.MoveNext(out ratvarUid, out var ratvarComp, out var ratvarMeta), Is.True);
                Assert.That(ratvarMeta.EntityPrototype?.ID, Is.EqualTo("SunriseRatvarJusticiar"));
                Assert.That(em.HasComponent<ParallaxComponent>(map.MapUid), Is.True);
                Assert.That(em.GetComponent<ParallaxComponent>(map.MapUid).Parallax, Is.EqualTo("ClockworkRatvar"));

                ratvarComp.MoveSpeed = 0f;
                ratvarComp.NextConsume = timing.CurTime;
                var rCoords = em.GetComponent<TransformComponent>(ratvarUid).Coordinates;
                var waves = GetShockWaves(em, "SunriseClockworkAwakeningShockWave");
                Assert.That(waves, Has.Length.EqualTo(1));
                Assert.That(em.GetComponent<TransformComponent>(waves[0]).Coordinates, Is.EqualTo(awakeningCoords));
                Assert.That(GetShockWaves(em, "SunriseClockworkHeartShockWave"), Is.Empty);
                nearHeathen = em.SpawnEntity("MobHuman", rCoords.Offset(new Vector2(2, 0)));
                farHeathen = em.SpawnEntity("MobHuman", rCoords.Offset(new Vector2(7, 0)));
                auraBorg = em.SpawnEntity("PlayerBorgBattery", rCoords.Offset(new Vector2(0, 2)));
                auraMouse = em.SpawnEntity("MobMouse", rCoords.Offset(new Vector2(-2, 0)));
                auraIan = em.SpawnEntity("MobCorgiIan", rCoords.Offset(new Vector2(0, -2)));
                existingClik = em.SpawnEntity("SunriseMobClockworkIan", rCoords.Offset(new Vector2(-1, -1)));
                damageSys.TryChangeDamage(existingClik, new DamageSpecifier { DamageDict = { ["Blunt"] = 25 } }, true);
            });

            // Проходим стадии Апокалипсиса до Flash/Finished.
            await pair.RunSeconds(0.6f);
            await server.WaitAssertion(() =>
            {
                Assert.That(rule.ApocalypseStage, Is.GreaterThanOrEqualTo(ClockworkApocalypseStage.Delta));
                Assert.That(em.GetComponent<AlertLevelComponent>(stationUid).CurrentAlertLevel, Is.EqualTo(rule.ApocalypseAlertLevel));
                Assert.That(em.EntityExists(nearHeathen), Is.False);
                Assert.That(em.HasComponent<ClockworkCultistComponent>(auraBorg), Is.True);
                Assert.That(em.EntityExists(auraMouse), Is.False);
                Assert.That(em.EntityExists(auraIan), Is.False);
                Assert.That(damageSys.GetPositiveDamage((existingClik, em.GetComponent<DamageableComponent>(existingClik))).GetTotal().Float(), Is.LessThan(25f));
                Assert.That(em.HasComponent<ClockworkCultistComponent>(cultist), Is.True);
                Assert.That(em.HasComponent<ClockworkCultistComponent>(farHeathen), Is.False);
            });

            await pair.RunSeconds(0.8f);
            // Длительность фронта зависит от фактически обработанной очереди.
            await WaitForConversion(pair, server.System<WorldConversionSystem>());
            await pair.RunTicksSync(1);

            await server.WaitAssertion(() =>
            {
                Assert.That(rule.ApocalypseStage, Is.EqualTo(ClockworkApocalypseStage.Finished));
                Assert.That(rule.ApocalypseActive, Is.False);
                Assert.That(rule.VictorySecured, Is.True);
                Assert.That(rule.ApocalypseOutcome, Is.EqualTo(ClockworkApocalypseOutcome.Completed));
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
                var tileRef = mapSys.GetTileRef(map.Grid.Owner, map.Grid.Comp, mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp, coords));
                Assert.That(((ContentTileDefinition) tiles[tileRef.Tile.TypeId]).ID, Is.EqualTo("FloorBrass"));
            });

            for (var i = 0; i < 40; i++)
            {
                await pair.RunTicksSync(5);
                if (ticker.RunLevel == GameRunLevel.PreRoundLobby)
                    break;
            }

            await server.WaitAssertion(() =>
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby)));
        }
        finally
        {
            await server.WaitPost(() =>
            {
                config.SetCVar(CCVars.RoundRestartTime, originalRestart);
                config.SetCVar(CCVars.GameLobbyEnabled, originalLobby);
            });
        }

        await pair.CleanReturnAsync();
    }

    [TestCase(5, false, false)]
    [TestCase(6, false, false)]
    [TestCase(6, false, true)]
    [TestCase(6, true, false)]
    public async Task RatvarSingularityContact(int level, bool waveStarted, bool existingEmergency)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var timing = server.ResolveDependency<IGameTiming>();
        var transforms = server.System<SharedTransformSystem>();
        var roundEnd = server.System<RoundEndSystem>();
        var map = await pair.CreateTestMap();
        var other = await pair.CreateTestMap();
        EntityUid station = default, remoteStation = default, ratvar = default, singularity = default;
        ClockworkCultRuleComponent rule = default!;
        TimeSpan? evacuation = null;
        string originalParallax = null;
        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 5);
            station = em.SpawnEntity("DevStation", MapCoordinates.Nullspace);
            remoteStation = em.SpawnEntity("DevStation", MapCoordinates.Nullspace);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            server.System<StationSystem>().AddGridToStation(remoteStation, other.Grid);
            originalParallax = em.TryGetComponent<ParallaxComponent>(map.MapUid, out var original) ? original.Parallax : null;
            if (existingEmergency)
            {
                roundEnd.RequestRoundEnd(TimeSpan.FromMinutes(2), checkCooldown: false);
                evacuation = roundEnd.ExpectedCountdownEnd;
            }

            var uid = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(uid);
            rule = em.GetComponent<ClockworkCultRuleComponent>(uid);
            rule.Stage = ClockworkCultStage.NeedsSummoning;
            rule.ApocalypseStage1Delay = 0f;
            rule.ApocalypseDeltaDelay = 0f;
            rule.ApocalypseClimaxDelay = 0f;
            rule.ApocalypseClimaxWaveOffset = waveStarted ? 0f : 5f;
            rule.ApocalypseClimaxDuration = waveStarted ? 0.8f : 10f;
            var heart = em.SpawnEntity(HeartProtoId, map.GridCoords);
            server.System<HeartOfRatvarSystem>().TransformHeartToArk((heart,
                em.GetComponent<HeartOfRatvarComponent>(heart), em.GetComponent<TransformComponent>(heart)));
            var ark = em.GetComponent<ArkOfClockworkJusticarComponent>(rule.ActiveArk!.Value);
            ark.Breaching = true;
            ark.BreachEndTime = timing.CurTime;
        });

        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            ratvar = rule.ActiveRatvar!.Value;
            Assert.That(em.HasComponent<Content.Server.Ghost.Roles.Components.GhostRoleComponent>(ratvar), Is.EqualTo(!waveStarted));
            Assert.That(rule.VictorySecured, Is.EqualTo(waveStarted));
            Assert.That(em.GetComponent<AlertLevelComponent>(station).IsLevelLocked, Is.True);
            Assert.That(em.GetComponent<AlertLevelComponent>(remoteStation).IsLevelLocked, Is.False);
            if (existingEmergency)
            {
                // Другая система меняет тревогу и затем блокирует тот же уровень.
                var alerts = server.System<AlertLevelSystem>();
                alerts.SetLevel(station, "Red", announce: false, playSound: false, force: true, locked: true);
                alerts.SetLevel(station, rule.ApocalypseAlertLevel, announce: false, playSound: false, force: true, locked: true);
            }
            em.GetComponent<RatvarJusticiarComponent>(ratvar).MoveSpeed = 0;
            transforms.SetMapCoordinates(ratvar, new MapCoordinates(new Vector2(100, 100), map.MapId));
            singularity = em.SpawnEntity("Singularity", new MapCoordinates(new Vector2(107, 100), map.MapId));
            server.System<SingularitySystem>().SetEnergy(singularity, level == 6 ? 5100 : 3000);
            Assert.That(em.GetComponent<SingularityComponent>(singularity).Level, Is.EqualTo(level));
            Assert.That(server.System<EventHorizonSystem>().CanConsumeEntity(singularity, ratvar,
                em.GetComponent<EventHorizonComponent>(singularity)), Is.False);
        });

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(singularity) && em.EntityExists(ratvar), Is.True);
            // Центр Ратвара ещё снаружи, но край его тела уже пересекает горизонт.
            transforms.SetMapCoordinates(singularity, new MapCoordinates(new Vector2(100 + level - 0.2f, 100), map.MapId));
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var averted = level == 6 && !waveStarted;
            Assert.That(em.EntityExists(ratvar), Is.EqualTo(level < 6));
            Assert.That(em.EntityExists(singularity), Is.EqualTo(level == 6));
            Assert.That(rule.VictorySecured, Is.EqualTo(waveStarted));
            Assert.That(rule.Stage, Is.EqualTo(averted ? ClockworkCultStage.HasFallen : ClockworkCultStage.HasRisen));
            Assert.That(rule.ApocalypseActive, Is.EqualTo(!averted));
            Assert.That(roundEnd.IsRoundEndRequested(), Is.EqualTo(averted));
            Assert.That(em.GetComponent<AlertLevelComponent>(station).IsLevelLocked, Is.EqualTo(!averted || existingEmergency));
            if (averted)
            {
                Assert.That(rule.ApocalypseOutcome, Is.EqualTo(ClockworkApocalypseOutcome.Averted));
                Assert.That(rule.ActiveRatvar, Is.Null);
                Assert.That(rule.ApocalypseAmbientStream, Is.Null);
                Assert.That(rule.ApocalypseChargeStream, Is.Null);
                Assert.That(rule.RevealStream, Is.Null);
                Assert.That(rule.ParallaxChanged, Is.False);
                Assert.That(server.System<HeartOfRatvarSystem>().BuildCurrentShaderPhaseEvent().Phase,
                    Is.EqualTo(ClockworkWorldShaderPhase.None));
                Assert.That(roundEnd.CantRecall, Is.True);
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                var restored = em.TryGetComponent<ParallaxComponent>(map.MapUid, out var current) ? current.Parallax : null;
                Assert.That(restored, Is.EqualTo(originalParallax));
                if (existingEmergency)
                    Assert.That(roundEnd.ExpectedCountdownEnd, Is.EqualTo(evacuation));
            }
        });

        if (waveStarted)
        {
            await pair.RunSeconds(0.85f);
            await WaitForConversion(pair, server.System<WorldConversionSystem>());
            await pair.RunTicksSync(3);
            await server.WaitAssertion(() =>
            {
                Assert.That(rule.ApocalypseOutcome, Is.EqualTo(ClockworkApocalypseOutcome.Completed));
                Assert.That(rule.VictorySecured, Is.True);
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            });
        }
        await pair.CleanReturnAsync();
    }

    /// <summary>Удаление или перенос сущности без игрового падения не меняет исход и не запускает эвакуацию.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task AvertedApocalypseAndEndedRuleCleanupTest(bool moveToOtherMap)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var roundEnd = server.System<RoundEndSystem>();
        var rules = server.System<ClockworkCultRuleSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var other = await pair.CreateTestMap();

        EntityUid ruleEnt = default;
        ClockworkCultRuleComponent rule = default!;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, coords, 2);
            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
            rule.Stage = ClockworkCultStage.HasRisen;
            rule.ApocalypseStage1Delay = 0.1f;
            rule.ApocalypseDeltaDelay = 0.2f;
            rule.ApocalypseClimaxDelay = 0.4f;
            rule.ApocalypseActive = true;
            rule.ApocalypseStage = ClockworkApocalypseStage.Presence;
            rule.ApocalypseStartTime = timing.CurTime;

            rule.ApocalypseMapId = map.MapId;
            var ratvarUid = em.SpawnEntity("SunriseRatvarJusticiar", coords);
            rule.ActiveRatvar = ratvarUid;
            if (moveToOtherMap)
                server.System<SharedTransformSystem>().SetCoordinates(ratvarUid, other.GridCoords);
            else
                em.DeleteEntity(ratvarUid);

            em.SpawnEntity("SunriseRatvarJusticiar", coords);
            em.SpawnEntity("SunriseRatvarJusticiar", other.GridCoords);
        });

        await pair.RunSeconds(0.6f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ApocalypseActive, Is.False);
            Assert.That(rule.ApocalypseStage, Is.EqualTo(ClockworkApocalypseStage.Finished));
            Assert.That(rule.ActiveRatvar, Is.Null);
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(roundEnd.IsRoundEndRequested(), Is.False);
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.HasRisen));
            Assert.That(rule.ApocalypseOutcome, Is.EqualTo(ClockworkApocalypseOutcome.Cancelled));
        });

        // Завершение правила очищает GetRule() и останавливает активные волны конверсии.
        await server.WaitPost(() =>
        {
            rule.ApocalypseActive = true;
            rule.ApocalypseStage = ClockworkApocalypseStage.Flash;
            rule.ApocalypseClimaxDuration = 0f;
            rule.ApocalypseClimaxStartTime = timing.CurTime;
            rule.ApocalypseConversionStarted = true;
            conversion.StartStationConversionWave(map.MapId, Vector2.Zero, "ClockworkWorldConversion", 1f);
            server.System<HeartOfRatvarSystem>().Update(0f);
            ticker.EndGameRule(ruleEnt);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(rules.GetRule(), Is.Null);
            Assert.That(conversion.HasPendingConversions, Is.False);
            Assert.That(rule.ApocalypseActive, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RatvarOffersOneMarauderThroughGhostMenu()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var ticker = server.System<GameTicker>();
        var ghosts = server.System<GhostRoleSystem>();
        ClockworkCultRuleComponent rule = default!;
        await server.WaitPost(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 6);
            var id = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(id);
            rule = em.GetComponent<ClockworkCultRuleComponent>(id);
            rule.Stage = ClockworkCultStage.NeedsSummoning;
            var heart = em.SpawnEntity("SunriseHeartOfRatvar", map.GridCoords);
            server.System<HeartOfRatvarSystem>().TransformHeartToArk((heart,
                em.GetComponent<HeartOfRatvarComponent>(heart), em.GetComponent<TransformComponent>(heart)));
            var ark = em.GetComponent<ArkOfClockworkJusticarComponent>(rule.ActiveArk!.Value);
            ark.Breaching = true;
            ark.BreachEndTime = server.Timing.CurTime;
            server.PlayerMan.SetAttachedEntity(pair.Player!, em.SpawnEntity("MobObserver", map.GridCoords));
        });
        await pair.RunTicksSync(4);
        await server.WaitAssertion(() =>
        {
            var uid = rule.ActiveRatvar!.Value;
            var role = em.GetComponent<GhostRoleComponent>(uid);
            var session = server.PlayerMan.GetSessionById(pair.Player!.UserId);
            Assert.That(ghosts.GhostRoles.Any(entry => entry.Owner == uid), Is.True);
            Assert.That(ghosts.Takeover(session, role.Identifier), Is.True);
            var mind = server.System<SharedMindSystem>().GetMind(session.UserId)!.Value;
            var mob = em.GetComponent<MindComponent>(mind).OwnedEntity!.Value;
            Assert.That(em.GetComponent<MetaDataComponent>(mob).EntityPrototype!.ID, Is.EqualTo("SunriseMobClockworkMarauder"));
            Assert.That(server.System<SharedRoleSystem>().MindHasRole<ClockworkCultistRoleComponent>(mind), Is.True);
            Assert.That(ghosts.Takeover(session, role.Identifier), Is.False);
            Assert.That(em.EntityExists(uid), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("direct")]
    [TestCase("queued")]
    [TestCase("container")]
    [TestCase("supermatter")]
    public async Task MissingPartsReturnOnlyWhileTheirSealsRemain(string deletion)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var system = server.System<HeartOfRatvarSystem>();
        EntityUid heart = default, ruleEntity = default;
        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 3);
            var ticker = server.System<GameTicker>();
            ruleEntity = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEntity);
            var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEntity);
            heart = em.SpawnEntity("SunriseHeartOfRatvar", map.GridCoords);
            rule.ActiveHeart = heart;
            rule.Stage = ClockworkCultStage.BreakSeals;
            var parts = new[]
            {
                em.SpawnEntity("SunriseClockworkSealDial", map.GridCoords),
                em.SpawnEntity("SunriseClockworkSealUpper", map.GridCoords),
                em.SpawnEntity("SunriseClockworkSealLower", map.GridCoords),
            };
            var bag = em.SpawnEntity("ClothingBackpack", map.GridCoords);
            var innerBag = em.SpawnEntity("ClothingBackpack", map.GridCoords);
            var containers = server.System<SharedContainerSystem>();
            var outer = containers.EnsureContainer<Container>(bag, "test");
            var inner = containers.EnsureContainer<Container>(innerBag, "test");
            containers.Insert(innerBag, outer, force: true);
            var crystal = em.SpawnEntity("SupermatterCrystal", map.GridCoords);
            foreach (var part in parts)
            {
                if (deletion == "queued")
                    em.QueueDeleteEntity(part);
                else if (deletion == "container")
                    Assert.That(containers.Insert(part, inner, force: true), Is.True);
                else if (deletion == "supermatter")
                {
                    var collision = new EndCollideEvent(crystal, part, "fix1", "fix1",
                        em.GetComponent<FixturesComponent>(crystal).Fixtures.First().Value,
                        em.GetComponent<FixturesComponent>(part).Fixtures.First().Value,
                        em.GetComponent<PhysicsComponent>(crystal), em.GetComponent<PhysicsComponent>(part));
                    em.EventBus.RaiseLocalEvent(crystal, ref collision);
                    Assert.That(em.IsQueuedForDeletion(part), Is.True);
                }
                else
                    em.DeleteEntity(part);
            }

            if (deletion == "container")
                em.DeleteEntity(bag);
            em.DeleteEntity(crystal);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            system.CheckPartsStationBounds();
            var parts = new List<(EntityUid Uid, ClockworkPartComponent Part)>();
            var partsQuery = em.EntityQueryEnumerator<ClockworkPartComponent>();
            while (partsQuery.MoveNext(out var uid, out var part))
            {
                parts.Add((uid, part));
            }

            Assert.That(parts.Select(p => p.Part.PartType), Is.EquivalentTo(ClockworkParts.Types));
            foreach (var (uid, _) in parts)
                Assert.That(em.GetComponent<TransformComponent>(uid).GridUid, Is.EqualTo(map.Grid.Owner));
            system.CheckPartsStationBounds();
            Assert.That(em.EntityQuery<ClockworkPartComponent>().Count(), Is.EqualTo(3));

            // Установленные детали не должны восстанавливаться.
            var heartComponent = em.GetComponent<HeartOfRatvarComponent>(heart);
            heartComponent.CurseDial = false;
            heartComponent.CurseUpper = false;
            heartComponent.CurseLower = false;
            foreach (var (uid, _) in parts)
                em.DeleteEntity(uid);
            system.CheckPartsStationBounds();
            Assert.That(em.EntityQuery<ClockworkPartComponent>(), Is.Empty);

            // Потеря Сердца откатывает ритуал и запрещает восстановление даже оставшихся печатей.
            heartComponent.CurseDial = true;
            em.DeleteEntity(heart);
            system.CheckPartsStationBounds();
            Assert.That(em.EntityQuery<ClockworkPartComponent>(), Is.Empty);
            em.DeleteEntity(ruleEntity);
        });
        await pair.CleanReturnAsync();
    }
}
