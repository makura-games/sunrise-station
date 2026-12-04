using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.Effects;
using Content.Shared._Sunrise.Effects;
using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared.EntityEffects;
using Content.IntegrationTests.Pair;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server._Sunrise.ClockworkCult.Ratvar;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.Atmos.Components;
using Content.Server.Chat;
using Content.Server.Disposal.Unit;
using Content.Server.GameTicking;
using Content.Server.Physics.Components;
using Content.Server.RoundEnd;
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
using Content.Shared.Disposal.Components;
using Content.Shared.DragDrop;
using Content.Shared.Emp;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mindshield.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Parallax;
using Content.Shared.Pinpointer;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Speech.Muting;
using Content.Shared.Standing;
using Content.Shared.StatusEffectNew;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Content.Shared.Vehicle.Systems;
using Content.Shared.Wall;
using Content.Shared.Warps;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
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
        });
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(victim) || em.IsQueuedForDeletion(victim), Is.True);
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
    public async Task ShockWaveStartsAtZeroOnlyOnFreshPvsArrival()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var (server, client) = pair;
        var entities = server.EntMan;
        var playback = client.System<SunriseShockWaveSystem>();
        var nearby = await pair.CreateTestMap();
        var remote = await pair.CreateTestMap();
        var originalBody = pair.Player!.AttachedEntity;
        EntityUid observer = default;
        NetEntity fresh = default, late = default;
        var pvsEnabled = server.CfgMan.GetCVar(Robust.Shared.CVars.NetPVS);

        try
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(Robust.Shared.CVars.NetPVS, true);
                observer = entities.SpawnEntity("MobHuman", nearby.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player, observer);
            });
            await pair.RunTicksSync(5);

            await server.WaitPost(() =>
            {
                fresh = entities.GetNetEntity(entities.SpawnEntity("SunriseClockworkHeartShockWave", nearby.GridCoords));
                late = entities.GetNetEntity(entities.SpawnEntity("SunriseClockworkAwakeningShockWave", remote.GridCoords));
            });

            var received = false;
            for (var i = 0; i < 10 && !received; i++)
            {
                await pair.RunTicksSync(1);
                await client.WaitAssertion(() =>
                {
                    if (!client.EntMan.TryGetEntity(fresh, out var uid))
                        return;

                    playback.FrameUpdate(0f);
                    Assert.That(playback.HasLocalWave(uid.Value), Is.True);
                    var coordinates = client.EntMan.GetComponent<TransformComponent>(uid.Value).Coordinates;
                    Assert.That(playback.LocalWaves.Single(wave => wave.Coordinates.Equals(coordinates)).Elapsed, Is.Zero);
                    received = true;
                });
            }

            Assert.That(received, Is.True);
            await pair.RunSeconds(0.18f);
            await client.WaitAssertion(() => Assert.That(client.EntMan.TryGetEntity(late, out _), Is.False));

            await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(observer, remote.GridCoords));
            await pair.RunTicksSync(4);
            await client.WaitAssertion(() =>
            {
                Assert.That(client.EntMan.TryGetEntity(late, out var uid), Is.True);
                Assert.That(playback.HasLocalWave(uid!.Value), Is.False);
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
        var coords = map.GridCoords;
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

                // Успешный призыв: выталкивает мобов, сбивает с ног не-культиста, спавнит 3 детали, блокирует 2-е Сердце.
                xformSys.SetCoordinates(cultist, coords);
                xformSys.SetCoordinates(nonCultist, coords.Offset(new Vector2(0.5f, 0)));
                Assert.That(heartSys.TryCompleteSummonHeartWithShard(altar, shard, cultist), Is.True);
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
        var coords = map.GridCoords;

        EntityUid ruleEnt = default, pointer = default, dial = default, upper = default, lower = default;
        EntityUid cultist = default, nonCultist = default;
        ClockworkCultRuleComponent rule = default!;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, coords, 3);
            ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, coords.Offset(new Vector2(30, 0)), 2);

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
            nonCultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 0)));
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
            Assert.That(heartSys.TryCompleteSummonHeartWithShard(altar, shard, cultist), Is.True);
            var heartUid = rule.ActiveHeart!.Value;
            var heartComp = em.GetComponent<HeartOfRatvarComponent>(heartUid);

            var partQuery = em.EntityQueryEnumerator<ClockworkPartComponent>();
            while (partQuery.MoveNext(out var uid, out var part))
            {
                xformSys.SetCoordinates(uid, coords);
                if (part.PartType == ClockworkPartType.Dial) dial = uid;
                else if (part.PartType == ClockworkPartType.Upper) upper = uid;
                else if (part.PartType == ClockworkPartType.Lower) lower = uid;
            }

            // Не-культист получает ожог при подборе или попытке тащить, а контейнеры (ящик/рюкзак/Bin/Disposal) защищены.
            var dmgBefore = dmgSys.GetAllDamage(nonCultist).GetTotal();
            handsSys.TryPickupAnyHand(nonCultist, upper);
            Assert.That(dmgSys.GetAllDamage(nonCultist).GetTotal(), Is.GreaterThan(dmgBefore));
            Assert.That(handsSys.IsHolding(nonCultist, upper), Is.False);

            Assert.That(pullingSys.TryStartPull(nonCultist, dial), Is.False);
            Assert.That(pullingSys.TryStartPull(cultist, dial), Is.True);
            pullingSys.TryStopPull(dial, em.GetComponent<PullableComponent>(dial), cultist);

            var crate = em.SpawnEntity("CrateGenericSteel", coords);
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

            // CheckPartsStationBounds возвращает деталь из космоса (даже в руке носителя).
            xformSys.SetMapCoordinates(lower, new MapCoordinates(new Vector2(500, 500), map.MapId));
            Assert.That(em.GetComponent<TransformComponent>(lower).GridUid, Is.Null);
            Assert.That(handsSys.TryPickupAnyHand(cultist, upper), Is.True);
            xformSys.SetMapCoordinates(cultist, new MapCoordinates(new Vector2(500, 500), map.MapId));
            heartSys.CheckPartsStationBounds();
            Assert.That(em.GetComponent<TransformComponent>(lower).GridUid, Is.EqualTo(map.Grid.Owner));
            Assert.That(em.GetComponent<TransformComponent>(upper).GridUid, Is.EqualTo(map.Grid.Owner));
            xformSys.SetCoordinates(cultist, coords);

            // Пинпоинтер в BreakSeals переключается по деталям Dial -> Upper -> Lower.
            var clockPin = em.GetComponent<ClockworkPinpointerComponent>(pointer);
            Assert.That(heartSys.TryCyclePinpointerMode((pointer, clockPin), cultist), Is.True);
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

        EntityUid ruleEnt = default, heartUid = default, mech = default, pilot = default, honker = default, borg = default;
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
            Assert.That(damageSys.GetTotalDamage(mech).Float(), Is.EqualTo(initialDamage).Within(0.01f));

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
            Assert.That(damageSys.GetTotalDamage(mech).Float(), Is.LessThan(initialDamage));

            Assert.That(GetShockWaves(em, "SunriseClockworkHeartShockWave").Where(uid => uid != firstHeartbeatWave),
                Has.Exactly(1).Items);
            Assert.That(GetShockWaves(em, em.GetComponent<HeartOfRatvarComponent>(heartUid).PulseEffectPrototype.Id),
                Has.Length.EqualTo(1));

            // Зачарованный импульс НЕ конвертирует новых мехов; проверяем EMP на необращённом борге.
            var secondMech = em.SpawnEntity("MechRipley", coords);
            var enemyBorg = em.SpawnEntity("PlayerBorgBattery", coords.Offset(new Vector2(0, -1)));
            var heart = em.GetComponent<HeartOfRatvarComponent>(heartUid);
            Assert.That(enchantSys.TryApplyEnchant(heartUid, heart.EmpEnchantId, cultist), Is.True);
            heart.NextPulse = TimeSpan.Zero;

            Assert.That(em.HasComponent<ClockworkMechComponent>(secondMech), Is.False);
            em.DeleteEntity(secondMech);
            borg = enemyBorg;
        });

        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<EmpDisabledComponent>(enemyHeadset), Is.True);
            Assert.That(powerCellSys.TryGetBatteryFromSlot(borg, out var borgBat), Is.True);
            Assert.That(batterySys.GetCharge(borgBat!.Value.AsNullable()), Is.LessThan(borgBat.Value.Comp.MaxCharge));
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
        int initialPower = 0;

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, coords, 8);
            var centerTile = mapSys.CoordinatesToTile(map.Grid.Owner, map.Grid.Comp, coords);
            mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, centerTile + new Vector2i(0, 3), Tile.Empty);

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
            Assert.That(em.EntityExists(farWall) && em.HasComponent<WallComponent>(farWall), Is.True);
            Assert.That(em.EntityExists(indestructibleWall) && em.HasComponent<WallComponent>(indestructibleWall), Is.True);

            var arkComp = em.GetComponent<ArkOfClockworkJusticarComponent>(arkUid);
            arkComp.StageAudioStream = em.SpawnEntity(null, coords);
            arkComp.PulseAudioStream = em.SpawnEntity(null, coords);

            var fatalDamage = new DamageSpecifier { DamageDict = { ["Blunt"] = 5000 } };
            damageSys.TryChangeDamage(arkUid, fatalDamage, ignoreResistances: true);

            Assert.That(em.EntityExists(arkUid), Is.True);
            Assert.That(arkComp.Disrupting, Is.True);
            Assert.That(arkComp.StageAudioStream, Is.Null);
            Assert.That(arkComp.PulseAudioStream, Is.Null);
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
    /// Проверяет полный цикл вознесения: прорыв Ковчега, появление Ратвара, ауру Ратвара, стадии Апокалипсиса, PostRound и рестарт раунда.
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
        var coords = map.GridCoords;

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
                ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
                ticker.StartGameRule(ruleEnt);
                rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEnt);
                rule.Stage = ClockworkCultStage.NeedsSummoning;
                rule.ApocalypseStage1Delay = 0.25f;
                rule.ApocalypseDeltaDelay = 0.45f;
                rule.ApocalypseClimaxDelay = 0.7f;
                rule.ApocalypseClimaxDuration = 0.8f;
                rule.ApocalypseClimaxWaveOffset = 0.1f;
                rule.ApocalypseClimaxFlashOffset = 0.45f;

                cultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(2, 0)));
                Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

                var heartUid = em.SpawnEntity(HeartProtoId, coords);
                var heartComp = em.GetComponent<HeartOfRatvarComponent>(heartUid);
                heartSys.TransformHeartToArk((heartUid, heartComp, em.GetComponent<TransformComponent>(heartUid)));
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
                Assert.That(GetShockWaves(em, "SunriseClockworkHeartShockWave"), Has.Length.EqualTo(2));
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
                Assert.That(damageSys.GetTotalDamage(existingClik).Float(), Is.LessThan(25f));
                Assert.That(em.HasComponent<ClockworkCultistComponent>(cultist), Is.True);
            });

            await pair.RunSeconds(0.8f);
            // Длительность фронта зависит от фактически обработанной очереди.
            await WaitForConversion(pair, server.System<WorldConversionSystem>());
            await pair.RunTicksSync(1);

            await server.WaitAssertion(() =>
            {
                Assert.That(rule.ApocalypseStage, Is.EqualTo(ClockworkApocalypseStage.Finished));
                Assert.That(rule.ApocalypseActive, Is.False);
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

    /// <summary>
    /// Проверяет отбитый Апокалипсис при удалении Ратвара до кульминации и полную остановку геймплея при EndGameRule.
    /// </summary>
    [Test]
    public async Task AvertedApocalypseAndEndedRuleCleanupTest()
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

            var ratvarUid = em.SpawnEntity("SunriseRatvarJusticiar", coords);
            rule.ActiveRatvar = ratvarUid;
            em.DeleteEntity(ratvarUid);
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

    /// <summary>
    /// Проверяет маппинг станционной конверсии (тройные шлюзы, направленные окна, стены) и финальную волну (окаменение vs иммунитеты и животные).
    /// </summary>
    [Test]
    public async Task StationConversionMappingAndFinalWaveTest()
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
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var dirWindowRot = Angle.FromDegrees(90);

        EntityUid indestructibleWall = default, normalHeathen = default, mindShieldHeathen = default, chaplain = default;
        EntityUid cultist = default, borgUid = default, scarabUid = default, aiCoreUid = default, mouse = default, ian = default;
        EntityUid emptyCore = default, waveMech = default, floorItem = default, storedItem = default, storedLight = default;
        EntityUid chaplainHeldItem = default;
        var pointLights = server.System<SharedPointLightSystem>();

        await server.WaitAssertion(() =>
        {
            ClockworkTestSetup.EnsureFloor(mapSys, tiles, map.Grid, coords, 6);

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
            Assert.That(server.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>()
                .TryPickupAnyHand(chaplain, chaplainHeldItem), Is.True);
            cultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(0, -1)));
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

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

            emptyCore = em.SpawnEntity("PlayerStationAiEmpty", coords.Offset(new Vector2(3, -3)));
            waveMech = em.SpawnEntity("MechRipley", coords.Offset(new Vector2(-3, -3)));
            floorItem = em.SpawnEntity("Wrench", coords.Offset(new Vector2(3, -2)));
            var backpack = em.SpawnEntity("ClothingBackpack", coords.Offset(new Vector2(3, -2)));
            storedItem = em.SpawnEntity("Wrench", coords);
            storedLight = em.SpawnEntity("Wrench", coords);
            Assert.That(containerSys.Insert(storedItem, containerSys.EnsureContainer<ContainerSlot>(backpack, "stage2-item")), Is.True);
            Assert.That(containerSys.Insert(storedLight, containerSys.EnsureContainer<ContainerSlot>(backpack, "stage2-light")), Is.True);
            var light = pointLights.EnsureLight(storedLight);
            pointLights.SetEnabled(storedLight, false, light);
            pointLights.SetRadius(storedLight, 5f, light);
            pointLights.SetEnergy(storedLight, 2f, light);

            Assert.That(worldConv.TryStartWaveFromPrototype(
                xformSys.ToMapCoordinates(coords), "SunriseRatvarWave", duration: 0.6f), Is.True);
        });

        await WaitForConversion(pair, worldConv);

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
            Assert.That(em.HasComponent<ClockworkConvertedAiCoreComponent>(emptyCore), Is.True);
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
            pointLights.SetEnabled(storedLight, true, light);
            Assert.That(light.Color, Is.EqualTo(Color.FromHex("#FFD700")));

            var lateBrain = em.SpawnEntity("StationAiBrain", coords);
            Assert.That(containerSys.Insert(lateBrain, containerSys.GetContainer(emptyCore, StationAiCoreComponent.Container)), Is.True);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(lateBrain), Is.True);

            Assert.That(em.EntityExists(mouse), Is.False);
            Assert.That(em.EntityExists(ian), Is.False);
            Assert.That(ids.GetValueOrDefault("SunriseMobClockworkMouse"), Is.EqualTo(1));
            Assert.That(ids.GetValueOrDefault("SunriseMobClockworkIan"), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }
}
