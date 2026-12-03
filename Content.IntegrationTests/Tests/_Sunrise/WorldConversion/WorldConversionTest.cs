using System.Collections.Generic;
using Content.Server.Polymorph.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Server.Mind;
using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared.Mech.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Vehicle.Systems;
using Content.Client._Sunrise.Effects;
using Robust.Client.Graphics;
using Robust.Client.GameObjects;
using IGameTiming = Robust.Shared.Timing.IGameTiming;
using System.Diagnostics;
using Content.IntegrationTests.Pair;
using Content.Shared._Sunrise.Effects;
using Content.Shared._Sunrise.EntityConditions;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects.EntitySpawning;
using Content.Shared.Whitelist;
using Robust.Shared.Utility;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.UnitTesting.Pool;
using System.Linq;
using Content.Server.Decals;
using Content.Shared.Decals;
using Robust.Shared.GameStates;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared._Sunrise.Mech;
using Content.Shared._Sunrise.AreaEffects;
using Content.Shared._Sunrise.EntityEffects.Effects;
using Content.Shared.Explosion.Components;
using Content.Shared.Item;
using Robust.Shared.Physics;
using Content.Shared.Maps;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.WorldConversion;

[TestFixture]
public sealed class WorldConversionTest
{
    private static readonly EntProtoId RulePrototype = "ClockworkCult";

    /// <summary>Оттенок дожидается позднего Sprite и восстанавливает цвет после снятия компонента.</summary>
    [Test]
    public async Task SpriteTintWaitsForLateSpriteTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var em = client.EntMan;
        var tintSystem = client.System<SunriseSpriteTintSystem>();
        var spriteSystem = client.System<SpriteSystem>();
        EntityUid entity = default;
        var original = Color.White.WithAlpha(0.5f);
        var tintColor = Color.Green;

        await client.WaitPost(() =>
        {
            entity = em.SpawnEntity(null, MapCoordinates.Nullspace);
            em.AddComponent<SunriseSpriteTintComponent>(entity).Color = tintColor;
            tintSystem.FrameUpdate(1f / 60);
            tintSystem.FrameUpdate(1f / 60);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<SpriteComponent>(entity), Is.False);
            Assert.That(em.GetComponent<SunriseSpriteTintComponent>(entity).OriginalColor, Is.Null);
        });
        await client.WaitPost(() =>
        {
            var sprite = em.AddComponent<SpriteComponent>(entity);
            spriteSystem.SetColor((entity, sprite), original);
            tintSystem.FrameUpdate(1f / 60);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<SpriteComponent>(entity).Color, Is.EqualTo(tintColor.WithAlpha(original.A)));
        });
        await client.WaitPost(() => em.RemoveComponent<SunriseSpriteTintComponent>(entity));
        await client.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<SpriteComponent>(entity).Color, Is.EqualTo(original));
        });
        await client.WaitPost(() => em.DeleteEntity(entity));
        await pair.CleanReturnAsync();
    }

    /// <summary>Квадратная расчистка соблюдает фильтры, сохраняет материалы и убирает появившиеся каркасы.</summary>
    [Test]
    public async Task GenericDismantleAreaPreservesDropsAndFiltersTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        EntityUid source = default, inside = default, outside = default, protectedWall = default, item = default, mob = default;
        ExplosiveComponent explosive = default!;
        var targets = new AreaEffectTargeting
        {
            Shape = AreaEffectShape.GridSquare,
            Radius = 1,
            IncludeSource = false,
            Whitelist = new EntityWhitelist { Components = ["Destructible", "Damageable"], RequireAll = true },
            Blacklist = new EntityWhitelist { Components = ["Item", "MobState", "Godmode"] },
        };
        await server.WaitPost(() =>
        {
            EnsureFloor(maps, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 4);
            var center = maps.GridTileToLocal(map.Grid, map.Grid.Comp, Vector2i.Zero);
            source = em.SpawnEntity(null, center);
            inside = em.SpawnEntity("SunriseTestDismantleExplosiveWall", center.Offset(Vector2.One));
            explosive = em.GetComponent<ExplosiveComponent>(inside);
            outside = em.SpawnEntity("WallSolid", center.Offset(new Vector2(2, 0)));
            protectedWall = em.SpawnEntity("WallPlastitaniumIndestructible", center.Offset(-Vector2.UnitX));
            item = em.SpawnEntity("Wrench", center);
            mob = em.SpawnEntity("MobHuman", center.Offset(Vector2.UnitY));
            var area = new SunriseAreaEffect
            {
                Targets = targets,
                Passes = 8,
                Effects = [new SunriseDismantle { RequireBlocking = true }],
            };
            server.System<SharedEntityEffectsSystem>().TryApplyEffect(source, area);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(inside) || em.IsQueuedForDeletion(inside), Is.True);
            Assert.That(em.Deleted(outside), Is.False);
            Assert.That(em.Deleted(protectedWall), Is.False);
            Assert.That(em.Deleted(item), Is.False);
            Assert.That(em.Deleted(mob), Is.False);
            Assert.That(explosive.Exploded, Is.False);
            var steel = 0;
            var stacks = em.AllEntityQueryEnumerator<StackComponent, MetaDataComponent, TransformComponent>();
            while (stacks.MoveNext(out _, out var stack, out var meta, out var xform))
            {
                if (xform.MapID == map.MapId && stack.StackTypeId.Id == "Steel")
                    steel += stack.Count;
            }
            Assert.That(steel, Is.GreaterThan(0));
            var remaining = new HashSet<EntityUid>();
            server.System<Content.Server._Sunrise.AreaEffects.AreaEffectSystem>()
                .CollectTargets(em.GetComponent<TransformComponent>(source).Coordinates, targets, remaining);
            foreach (var uid in remaining)
            {
                if (uid == protectedWall || em.HasComponent<ItemComponent>(uid) ||
                    em.HasComponent<Content.Shared.Mobs.Components.MobStateComponent>(uid) ||
                    !em.TryGetComponent<FixturesComponent>(uid, out var fixtures))
                    continue;
                Assert.That(fixtures.Fixtures.Values.Any(f => f.Hard && f.CollisionLayer != 0), Is.False,
                    "После расчистки остался блокирующий каркас.");
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Обращение давно созданного меха запускает клиентскую анимацию, а повторный ремонт её не повторяет.</summary>
    [Test]
    public async Task ClockworkMechConversionAnimationStartsAtConversionTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var originalBody = pair.Player!.AttachedEntity;
        var appearance = server.System<SharedAppearanceSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        EntityUid mech = default;
        NetEntity netMech = default;
        TimeSpan convertedAt = default;
        EntityUid conversionEffect = default;

        int CountConversionEffects()
        {
            var count = 0;
            var query = client.EntMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var metadata, out var transform))
            {
                if (metadata.EntityPrototype?.ID != "SunriseClockworkMechConvertEffect" ||
                    transform.ParentUid != client.EntMan.GetEntity(netMech))
                    continue;
                conversionEffect = uid;
                count++;
            }
            return count;
        }

        try
        {
            await server.WaitPost(() =>
            {
                EnsureFloor(server.System<SharedMapSystem>(),
                    server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 3);
                var observer = em.SpawnEntity("MobHuman", map.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player, observer);
                mech = em.SpawnEntity("MechRipley", map.GridCoords.Offset(new Vector2(1, 0)));
                netMech = em.GetNetEntity(mech);
            });
            // Время создания уже слишком старое для короткого окна воспроизведения конверсии.
            await pair.RunSeconds(1);
            await client.WaitAssertion(() => Assert.That(CountConversionEffects(), Is.Zero));

            await server.WaitPost(() =>
            {
                convertedAt = timing.CurTime;
                server.System<SharedEntityEffectsSystem>().TryApplyEffect(mech,
                    new SunriseConvertMech { Conversion = "SunriseClockworkMechConversion" });
            });
            await pair.RunSeconds(0.2f);
            await client.WaitAssertion(() =>
            {
                Assert.That(client.EntMan.HasComponent<ClockworkMechComponent>(client.EntMan.GetEntity(netMech)), Is.True);
                Assert.That(CountConversionEffects(), Is.EqualTo(1));
                Assert.That(client.System<AnimationPlayerSystem>()
                    .HasRunningAnimation(conversionEffect, "SunriseClockworkMechConversion"), Is.True);
            });
            await client.WaitPost(() => client.System<AnimationPlayerSystem>().FrameUpdate(0.1f));
            await client.WaitAssertion(() =>
                Assert.That(client.EntMan.GetComponent<SpriteComponent>(conversionEffect).Color.A, Is.GreaterThan(0)));
            await server.WaitAssertion(() =>
            {
                Assert.That(appearance.TryGetData<TimeSpan>(mech, ClockworkMechVisuals.ConversionTime, out var timestamp), Is.True);
                Assert.That(timestamp, Is.EqualTo(convertedAt));
            });

            await pair.RunSeconds(1.5f);
            await client.WaitAssertion(() => Assert.That(CountConversionEffects(), Is.Zero));
            await server.WaitPost(() =>
                server.System<SharedEntityEffectsSystem>().TryApplyEffect(mech,
                    new SunriseConvertMech { Conversion = "SunriseClockworkMechConversion" }));
            await pair.RunSeconds(0.2f);
            await client.WaitAssertion(() => Assert.That(CountConversionEffects(), Is.Zero));
            await server.WaitAssertion(() =>
            {
                Assert.That(appearance.TryGetData<TimeSpan>(mech, ClockworkMechVisuals.ConversionTime, out var timestamp), Is.True);
                Assert.That(timestamp, Is.EqualTo(convertedAt));
            });
        }
        finally
        {
            await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player,
                originalBody is { } uid && em.EntityExists(uid) ? uid : null));
        }
        await pair.CleanReturnAsync();
    }

    /// <summary>Профиль обращения меха работает без культа и сохраняет допущенного пилота, урон и оснащение.</summary>
    [Test]
    public async Task GenericMechConversionProfileTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            EnsureFloor(maps, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 3);
            var mech = em.SpawnEntity("MechRipley", map.GridCoords);
            var protectedMech = em.SpawnEntity("MechHonker", map.GridCoords);
            var pilot = em.SpawnEntity("MobHuman", map.GridCoords);
            var vehicles = server.System<VehicleSystem>();
            Assert.That(vehicles.TryEnter(mech, pilot), Is.True);
            var data = em.GetComponent<MechComponent>(mech);
            var damage = server.System<DamageableSystem>();
            var damageable = em.GetComponent<DamageableComponent>(mech);
            damage.SetDamage((mech, damageable), new DamageSpecifier { DamageDict = { ["Blunt"] = data.MaxIntegrity * 0.75f } });
            var effect = new SunriseConvertMech { Conversion = "SunriseTestMechConversion" };
            var effects = server.System<SharedEntityEffectsSystem>();
            effects.TryApplyEffect(mech, effect);
            Assert.That(em.GetComponent<ConvertedMechComponent>(mech).Profile.Id, Is.EqualTo("SunriseTestMechConversion"));
            Assert.That(em.HasComponent<ClockworkMechComponent>(mech), Is.False);
            Assert.That(vehicles.TryGetOperator(mech, out var currentPilot), Is.True);
            Assert.That(currentPilot!.Value.Owner, Is.EqualTo(pilot));
            Assert.That(damage.GetPositiveDamage((mech, damageable)).GetTotal(),
                Is.EqualTo(data.MaxIntegrity * 0.75f));
            effects.TryApplyEffect(mech, effect);
            Assert.That(damage.GetPositiveDamage((mech, damageable)).GetTotal(),
                Is.EqualTo(data.MaxIntegrity * 0.5f));
            effects.TryApplyEffect(protectedMech, effect);
            Assert.That(em.HasComponent<ConvertedMechComponent>(protectedMech), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Обычная волна доставляет экранный эффект игроку и освобождает клиентский оверлей после импульса.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task GenericWavePlayerPresentationTest(bool onStart)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var originalBody = pair.Player!.AttachedEntity;
        try
        {
            await server.WaitPost(() =>
            {
                var maps = server.System<SharedMapSystem>();
                EnsureFloor(maps, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 3);
                var player = em.SpawnEntity("MobHuman",
                    onStart ? map.GridCoords.Offset(new Vector2(3, 0)) : map.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player, player);
                EntityEffect[] presentation = [new SunriseScreenPulse
                {
                    Shader = "GreyscaleFullscreen",
                    Duration = 1,
                    ShakeAmplitude = 0.2f,
                }];
                var settings = new WorldConversionWaveSettings
                {
                    Duration = 2,
                    Radius = 2,
                    StartPlayerEffects = onStart ? presentation : [],
                    PlayerEffects = onStart ? [] : presentation,
                };
                Assert.That(server.System<WorldConversionSystem>().TryStartWave(
                    server.System<SharedTransformSystem>().ToMapCoordinates(map.GridCoords),
                    "SunriseHumanoidWaveConversion", settings), Is.True);
            });
            await pair.RunSeconds(0.3f);
            await pair.Client.WaitAssertion(() =>
                Assert.That(pair.Client.ResolveDependency<IOverlayManager>().HasOverlay<SunriseScreenPulseOverlay>(), Is.True));
            await pair.RunSeconds(2);
            await pair.Client.WaitAssertion(() =>
                Assert.That(pair.Client.ResolveDependency<IOverlayManager>().HasOverlay<SunriseScreenPulseOverlay>(), Is.False));

            // Волна Ратвара не запускает экранный шейдер ни при старте, ни при пересечении фронта.
            var conversion = server.System<WorldConversionSystem>();
            await server.WaitAssertion(() =>
                Assert.That(conversion.TryStartWaveFromPrototype(
                    server.System<SharedTransformSystem>().ToMapCoordinates(map.GridCoords),
                    "SunriseRatvarWave", duration: 0.6f, radius: 2), Is.True));
            await pair.RunSeconds(0.3f);
            await pair.Client.WaitAssertion(() =>
                Assert.That(pair.Client.ResolveDependency<IOverlayManager>().HasOverlay<SunriseScreenPulseOverlay>(), Is.False));
            await RunWaveToCompletion(pair, conversion);
        }
        finally
        {
            await server.WaitPost(() =>
                server.PlayerMan.SetAttachedEntity(pair.Player,
                    originalBody is { } uid && em.EntityExists(uid) ? uid : null));
        }
        await pair.CleanReturnAsync();
    }

    /// <summary>Проверяет скорость в сетевом протоколе и совпадение клиентского кольца с фронтом при обновлениях 10 Гц.</summary>
    [Test]
    public async Task ControlledWaveVisualTracksConversionWithoutPersistentOffsetTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var waves = server.System<SharedSunriseExpandingWaveSystem>();
        var map = await pair.CreateTestMap();
        var originalBody = pair.Player!.AttachedEntity;
        var waveId = 0u;
        try
        {
            await server.WaitPost(() =>
            {
                var observer = em.SpawnEntity("MobHuman", map.GridCoords);
                server.PlayerMan.SetAttachedEntity(pair.Player, observer);
                waveId = waves.SpawnWave(map.MapId, map.MapCoords.Position, 0, 100, 10,
                    new SunriseWaveVisualProfile(), trackWaveId: true, controlled: true);
                waves.UpdateProgress(waveId, map.MapId, 0, 2.5f);
            });
            await pair.RunTicksSync(10);
            await client.WaitAssertion(() =>
            {
                var received = client.ResolveDependency<IOverlayManager>()
                    .GetOverlay<SunriseExpandingWaveOverlay>().GetWaveState(waveId);
                Assert.That(received, Is.Not.Null);
                Assert.That(received!.Value.Controlled, Is.True);
                Assert.That(received.Value.Speed, Is.EqualTo(10).Within(0.001f));
                var start = new SunriseExpandingWaveEvent(waveId, map.MapId, Vector2.Zero, 0, 100,
                    received.Value.Speed, 3, 1, Color.White, Color.Cyan, Color.Blue, controlled: true);
                var overlay = new SunriseExpandingWaveOverlay();
                overlay.AddWave(start);
                var timestamp = client.ResolveDependency<IGameTiming>().CurTime;
                var sequence = 1u;
                const float dt = 1f / 60;
                var lastRadius = 0f;
                var lastBound = 0f;
                // Кадры идут 60 Гц, сервер подтверждает фронт раз в шесть кадров.
                for (var frame = 0; frame < 60; frame++)
                {
                    if (frame % 6 == 0)
                    {
                        var radius = frame * dt * start.Speed;
                        lastBound = radius + start.Speed * 0.25f;
                        overlay.ApplyProgress(new SunriseExpandingWaveProgressEvent(start.WaveId, start.MapId,
                            sequence++, radius, lastBound, timestamp + TimeSpan.FromSeconds(frame * dt)));
                    }
                    overlay.UpdateWaves(dt);
                    var actual = overlay.GetWaveState(start.WaveId)!.Value.Radius;
                    Assert.That(actual, Is.GreaterThanOrEqualTo(lastRadius));
                    Assert.That(actual, Is.EqualTo((frame + 1) * dt * start.Speed).Within(0.25f));
                    lastRadius = actual;
                }
                // Потеря пакетов ограничивает прогноз серверной границей.
                for (var frame = 0; frame < 120; frame++)
                    overlay.UpdateWaves(dt);
                Assert.That(overlay.GetWaveState(start.WaveId)!.Value.Radius, Is.LessThanOrEqualTo(lastBound + 0.001f));

                var snapshot = new SunriseExpandingWaveOverlay();
                snapshot.AddWave(start);
                snapshot.ApplyProgress(new SunriseExpandingWaveProgressEvent(start.WaveId, start.MapId,
                    1, 8, 10.5f, timestamp));
                Assert.That(snapshot.GetWaveState(start.WaveId)!.Value.Radius, Is.EqualTo(8));
                overlay.DisposeShaders();
                snapshot.DisposeShaders();
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                waves.StopWave(waveId);
                server.PlayerMan.SetAttachedEntity(pair.Player,
                    originalBody is { } uid && em.EntityExists(uid) ? uid : null);
            });
        }
        await pair.CleanReturnAsync();
    }

    /// <summary>Проверяет запуск независимой волны событием, точную границу и штатные эффекты сущностей.</summary>
    [Test]
    public async Task GenericWaveUsesExactRadiusEffectsAndRequestEventTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var transform = server.System<SharedTransformSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var map = await pair.CreateTestMap();
        var wood = tiles["FloorWood"].TileId;
        var steel = tiles["FloorSteel"].TileId;
        EntityUid inside = default, outside = default;

        await server.WaitPost(() =>
        {
            EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 3, "FloorSteel");
            var center = maps.GridTileToLocal(map.Grid, map.Grid.Comp, Vector2i.Zero);
            inside = em.SpawnEntity("SunriseTestConversionSource", center);
            outside = em.SpawnEntity("SunriseTestConversionSource",
                new EntityCoordinates(map.Grid, center.Position + Vector2.One));
            em.SpawnEntity("SunriseTestWaveEffectCandidate", center);
            em.SpawnEntity("SunriseTestWaveEffectCandidate",
                new EntityCoordinates(map.Grid, center.Position + new Vector2(1.25f, 0)));
            em.SpawnEntity("SunriseTestWaveEffectCandidate",
                new EntityCoordinates(map.Grid, center.Position + new Vector2(1.26f, 0)));
            var spawn = new SpawnEntity
            {
                Entity = "Paper",
                Conditions = [new SunriseWhitelistCondition
                {
                    Whitelist = new EntityWhitelist { Components = ["MobState"] },
                }],
            };
            var settings = new WorldConversionWaveSettings
            {
                Radius = 1.25f,
                Duration = 0.6f,
                Effects = [spawn],
                Visual = new SunriseWaveVisualProfile { CrestColor = Color.Purple },
            };
            var request = new WorldConversionWaveRequestedEvent(center,
                "SunriseTestNeutralWorldConversion", settings);
            em.EventBus.RaiseEvent(EventSource.Local, request);
            Assert.That(request.Started, Is.True);
            Assert.That(conversion.TryStartWave(transform.ToMapCoordinates(center),
                "SunriseTestNeutralWorldConversion", new WorldConversionWaveSettings { Radius = 2 }), Is.False);
            Assert.That(conversion.TryStartWave(transform.ToMapCoordinates(center),
                "SunriseTestNeutralWorldConversion", new WorldConversionWaveSettings { Radius = float.NaN }),
                Is.False);
            Assert.That(conversion.HasPendingConversions, Is.True);
            // Изменение настроек вызывающей системы не меняет уже принятый запрос.
            settings.Radius = 10;
            spawn.Number = 100;
        });

        await RunWaveToCompletion(pair, conversion);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(inside) || em.IsQueuedForDeletion(inside), Is.True);
            Assert.That(em.Deleted(outside), Is.False);
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile.TypeId, Is.EqualTo(wood));
            Assert.That(maps.GetTileRef(map.Grid, new Vector2i(1, 0)).Tile.TypeId, Is.EqualTo(wood));
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.One).Tile.TypeId, Is.EqualTo(steel));
            var papers = 0;
            var query = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapID == map.MapId && meta.EntityPrototype?.ID == "Paper")
                    papers++;
            }
            Assert.That(papers, Is.EqualTo(2));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Проверяет карты замен культовых прототипов волн и изоляцию переопределённых настроек.</summary>
    [TestCase("SunriseRatvarWave", "FloorBrass", "WallClock", "PinionAirlock")]
    [TestCase("SunriseBloodCultWave", "CultFloor", "WallCult", "AirlockGlassCult")]
    public async Task CultWavePrototypeConvertsEnvironmentTest(string waveId, string floorId, string wallId, string doorId)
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
        MapCoordinates center = default;

        await server.WaitPost(() =>
        {
            EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 5, "FloorSteel");
            var coords = maps.GridTileToLocal(map.Grid, map.Grid.Comp, Vector2i.Zero);
            center = transform.ToMapCoordinates(coords);
            wall = em.SpawnEntity("WallSolid", coords.Offset(Vector2.UnitX));
            door = em.SpawnEntity("Airlock", coords.Offset(2 * Vector2.UnitX));
            outside = em.SpawnEntity("WallSolid", coords.Offset(4 * Vector2.UnitX));
            protectedWall = em.SpawnEntity("WallCultIndestructible", coords.Offset(-Vector2.UnitX));
            Assert.That(conversion.TryStartWaveFromPrototype(center, waveId, duration: 0.6f, radius: 3.5f), Is.True);
            Assert.That(conversion.TryStartWaveFromPrototype(center, waveId), Is.False);
            var original = prototypes.Index<WorldConversionWavePrototype>(waveId);
            Assert.That(original.Settings.Duration, Is.EqualTo(19));
            Assert.That(original.Settings.Radius, Is.Null);
        });
        await RunWaveToCompletion(pair, conversion);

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
    public async Task HumanoidWavePrototypeUsesNativePolymorphTest(string waveId, string target)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var conversion = server.System<WorldConversionSystem>();
        var maps = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var minds = server.System<MindSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        EntityUid humanoid = default, outside = default, mouse = default, paper = default, mind = default, child = default;
        MapCoordinates center = default;

        await server.WaitPost(() =>
        {
            EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 5, "FloorSteel");
            var coords = maps.GridTileToLocal(map.Grid, map.Grid.Comp, Vector2i.Zero);
            center = transform.ToMapCoordinates(coords);
            humanoid = em.SpawnEntity("MobHuman", coords);
            outside = em.SpawnEntity("MobHuman", coords.Offset(4 * Vector2.UnitX));
            mouse = em.SpawnEntity("MobMouse", coords.Offset(-Vector2.UnitX));
            paper = em.SpawnEntity("Paper", coords);
            var created = minds.CreateMind(null, "Wave test");
            mind = created.Owner;
            minds.TransferTo(mind, humanoid);
            Assert.That(conversion.TryStartWaveFromPrototype(center, waveId, duration: 0.6f, radius: 2), Is.True);
        });
        await RunWaveToCompletion(pair, conversion);
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            child = em.GetComponent<MindComponent>(mind).OwnedEntity!.Value;
            Assert.That(child, Is.Not.EqualTo(humanoid));
            Assert.That(em.GetComponent<MetaDataComponent>(child).EntityPrototype!.ID, Is.EqualTo(target));
            Assert.That(em.GetComponent<PolymorphedEntityComponent>(child).Parent, Is.EqualTo(humanoid));
            Assert.That(em.GetComponent<TransformComponent>(outside).MapID, Is.EqualTo(map.MapId));
            Assert.That(em.HasComponent<PolymorphedEntityComponent>(outside), Is.False);
            Assert.That(em.HasComponent<PolymorphedEntityComponent>(mouse), Is.False);
            Assert.That(em.Deleted(paper), Is.False);
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile.TypeId, Is.EqualTo(tiles["FloorSteel"].TileId));
            if (target == "MobFelinid")
                Assert.That(em.GetComponent<HumanoidProfileComponent>(child).Species.Id, Is.EqualTo("Felinid"));
            Assert.That(conversion.TryStartWaveFromPrototype(center, waveId, duration: 0.6f, radius: 2), Is.True);
        });
        await RunWaveToCompletion(pair, conversion);
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(child));
            Assert.That(em.GetComponent<PolymorphedEntityComponent>(child).Parent, Is.EqualTo(humanoid));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Конвертирует настоящую Delta целиком либо в заданном радиусе и сверяет все исходные тайлы.</summary>
    [TestCase(null, "ClockworkWorldConversion")]
    [TestCase(24f, "SunriseTestNeutralWorldConversion")]
    public async Task SunriseDeltaConversionWaveTest(float? radius, string conversionMap)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        // Загружаем все сущности и чанки карты, сохраняя паузу для изоляции конверсии от атмосферы и раундовых спавнеров.
        var map = new TestMapData();
        await server.WaitPost(() =>
        {
            var loader = server.System<MapLoaderSystem>();
            Assert.That(loader.TryLoadMap(new ResPath("/Maps/_Sunrise/Station/delta.yml"),
                out var loadedMap, out var grids,
                DeserializationOptions.Default with { InitializeMaps = false }), Is.True);
            map.MapUid = loadedMap!.Value.Owner;
            map.MapId = loadedMap.Value.Comp.MapId;
            map.Grid = grids!.Single();
        });
        var before = new Dictionary<Vector2i, Tile>();
        var structures = new List<(EntityUid Uid, string Prototype, bool Reached)>();
        var expectedPrototypes = new Dictionary<string, string>
        {
            ["WallSolid"] = "WallClock",
            ["WallReinforced"] = "WallClockReinforced",
            ["Airlock"] = "PinionAirlock",
            ["AirlockGlass"] = "PinionAirlockGlass",
            ["Table"] = "TableBrass",
            ["Chair"] = "ChairBrass",
        };
        var target = tiles[conversionMap == "ClockworkWorldConversion" ? "FloorBrass" : "FloorWood"].TileId;
        var epicenter = Vector2.Zero;
        var expectedChanges = 0;
        var expectedOutside = 0;
        var report = string.Empty;

        await server.WaitPost(() =>
        {
            foreach (var tile in maps.GetAllTiles(map.Grid, map.Grid.Comp))
                before.Add(tile.GridIndices, tile.Tile);
            Assert.That(before.Count, Is.GreaterThan(10000), "Загружена неполная Delta.");
            var centerTile = before.Keys.MinBy(index => ((Vector2)index - map.Grid.Comp.LocalAABB.Center).LengthSquared());
            epicenter = transform.ToMapCoordinates(maps.GridTileToLocal(map.Grid, map.Grid.Comp, centerTile)).Position;
            var query = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (xform.MapID != map.MapId || meta.EntityPrototype is not { } prototype ||
                    !expectedPrototypes.ContainsKey(prototype.ID))
                    continue;
                var reached = radius == null ||
                    Vector2.DistanceSquared(transform.GetWorldPosition(xform), epicenter) <= radius.Value * radius.Value;
                structures.Add((uid, prototype.ID, reached));
            }
            foreach (var (indices, tile) in before)
            {
                var position = transform.ToMapCoordinates(maps.GridTileToLocal(map.Grid, map.Grid.Comp, indices)).Position;
                if (radius is { } limit && Vector2.DistanceSquared(position, epicenter) > limit * limit)
                    expectedOutside++;
                else if (tile.TypeId != target)
                    expectedChanges++;
            }
            var center = new MapCoordinates(epicenter, map.MapId);
            var started = conversionMap == "ClockworkWorldConversion"
                ? conversion.TryStartWaveFromPrototype(center, "SunriseRatvarWave", duration: 19, radius: radius)
                : conversion.TryStartWave(center, conversionMap,
                    new WorldConversionWaveSettings { Radius = radius, Duration = 1 });
            Assert.That(started, Is.True);
        });

        var watch = Stopwatch.StartNew();
        await RunWaveToCompletion(pair, conversion);
        watch.Stop();

        await server.WaitAssertion(() =>
        {
            foreach (var (indices, oldTile) in before)
            {
                var position = transform.ToMapCoordinates(maps.GridTileToLocal(map.Grid, map.Grid.Comp, indices)).Position;
                var reached = radius == null || Vector2.DistanceSquared(position, epicenter) <= radius.Value * radius.Value;
                var actual = maps.GetTileRef(map.Grid, indices).Tile;
                if (reached)
                    Assert.That(actual.TypeId, Is.EqualTo(target), $"Тайл {indices} не обращён.");
                else
                    Assert.That(actual, Is.EqualTo(oldTile), $"Тайл {indices} изменён за пределами радиуса.");
            }
            Assert.That(conversion.WaveConvertedTiles, Is.EqualTo(expectedChanges));
            if (radius == null)
            {
                Assert.That(structures.Count, Is.GreaterThan(100));
                foreach (var (uid, _, _) in structures)
                    Assert.That(em.Deleted(uid) || em.IsQueuedForDeletion(uid), Is.True);
                var actualCounts = expectedPrototypes.Values.Distinct().ToDictionary(id => id, _ => 0);
                var query = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out _, out var meta, out var xform))
                {
                    if (xform.MapID == map.MapId && meta.EntityPrototype is { } prototype &&
                        actualCounts.ContainsKey(prototype.ID))
                        actualCounts[prototype.ID]++;
                }
                foreach (var group in structures.GroupBy(source => expectedPrototypes[source.Prototype]))
                    Assert.That(actualCounts[group.Key], Is.GreaterThanOrEqualTo(group.Count()));
            }
            else
            {
                Assert.That(expectedChanges, Is.GreaterThan(100));
                Assert.That(expectedOutside, Is.GreaterThan(10000));
                foreach (var (uid, prototype, reached) in structures)
                {
                    if (!reached)
                    {
                        Assert.That(em.Deleted(uid), Is.False);
                        Assert.That(em.GetComponent<MetaDataComponent>(uid).EntityPrototype!.ID, Is.EqualTo(prototype));
                    }
                }
            }
            report =
                $"Delta wave: radius={radius?.ToString() ?? "full"}, sourceTiles={before.Count}, converted={expectedChanges}, " +
                $"outside={expectedOutside}, structures={structures.Count}, elapsed={watch.Elapsed.TotalMilliseconds:F1}ms, " +
                $"tiles={conversion.WaveTileMilliseconds:F1}ms, decals={conversion.WaveDecalMilliseconds:F1}ms, " +
                $"maxUpdate={conversion.WaveMaxUpdateMilliseconds:F1}ms, maxTileBatch={conversion.WaveMaxTileBatchMilliseconds:F1}ms";
        });
        TestContext.Out.WriteLine(report);
        await server.WaitPost(() => maps.DeleteMap(map.MapId));
        await pair.CleanReturnAsync();
    }

    private static async Task RunWaveToCompletion(TestPair pair, WorldConversionSystem conversion)
    {
        // Верхняя граница — две минуты игрового времени; завершение проверяется каждые десять тиков.
        for (var ticks = 0; ticks < 3600; ticks += 10)
        {
            await pair.RunTicksSync(10);
            var pending = true;
            await pair.Server.WaitAssertion(() => pending = conversion.HasPendingConversions);
            if (!pending)
                return;
        }
        Assert.Fail("Волна не завершилась за 3600 тиков.");
    }


    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  id: SunriseTestDismantleExplosiveWall
  parent: WallSolid
  components:
  - type: Explosive
    explosionType: Default
    totalIntensity: 100
  - type: Destructible
    thresholds:
    - trigger:
        !type:DamageTrigger
        damage: 250
      behaviors:
      - !type:SpawnEntitiesBehavior
        spawn:
          SheetSteel1:
            min: 1
            max: 1
      - !type:ChangeConstructionNodeBehavior
        node: girder

- type: mechConversion
  id: SunriseTestMechConversion
  operatorWhitelist:
    components: [HumanoidProfile]
  blacklist:
    components: [ClockworkMechProtection]
  repairFraction: 0.25
  emag: false
  clearAccess: false
  unlockEquipment: false

- type: worldConversionMap
  id: SunriseTestNeutralWorldConversion
  defaultFloorTile: FloorWood
  protectedPrototypes: [TableBrass]
  entityConversions:
    TableBrass: ChairBrass
    SunriseTestConversionSource: SunriseTestConversionTarget

- type: entity
  id: SunriseTestConversionSource

- type: entity
  id: SunriseTestConversionTarget

- type: entity
  id: SunriseTestWaveEffectCandidate
  components:
  - type: MobState

- type: entity
  parent: SheetSteel
  id: SunriseTestConversionSteelLargeStack
  components:
  - type: Stack
    stackType: Steel
    maxCountOverride: 50

- type: entity
  id: SunriseTestProtectedConversionChild
  parent: WallPlastitaniumIndestructible
  components:
  - type: Damageable

- type: entity
  id: SunriseTestIndestructibleLookalike
  parent: WallSolid

- type: worldConversionMap
  id: SunriseTestConversionPolicy
  protectedPrototypes: [WallPlastitaniumIndestructible]
  wallConversionChance: 1
  wallConversions:
    BaseWall: WallClock

- type: worldConversionMap
  id: SunriseTestMultipleConversionPolicy
  parentConversionPriority: [AirlockGlass, Airlock]
  protectedPrototypes: [SunriseTestPolicyProtected, SunriseTestPolicyNearProtection]
  protectionExceptions: [SunriseTestPolicyException]
  entityConversions:
    SunriseTestPolicyBase: SunriseTestPolicyResult
    Airlock: SunriseTestPolicyResult
    AirlockGlass: SunriseTestPolicyGlassResult
    SunriseTestPolicyDirect: SunriseTestPolicyDirectResult

- type: entity
  id: SunriseTestPolicyResult

- type: entity
  id: SunriseTestPolicyGlassResult

- type: entity
  id: SunriseTestPolicyDirectResult

- type: entity
  id: SunriseTestPolicyBase
  abstract: true

- type: entity
  id: SunriseTestPolicyProtected
  abstract: true
  parent: SunriseTestPolicyBase

- type: entity
  id: SunriseTestPolicyException
  abstract: true
  parent: SunriseTestPolicyProtected

- type: entity
  id: SunriseTestPolicyNearException
  parent: SunriseTestPolicyException

- type: entity
  id: SunriseTestPolicyNearProtection
  parent: SunriseTestPolicyException

- type: entity
  id: SunriseTestPolicyTieAB
  parent: [SunriseTestPolicyException, SunriseTestPolicyProtected]

- type: entity
  id: SunriseTestPolicyTieBA
  parent: [SunriseTestPolicyProtected, SunriseTestPolicyException]

- type: entity
  id: SunriseTestPolicyPriorityAB
  parent: [Airlock, AirlockGlass]

- type: entity
  id: SunriseTestPolicyPriorityBA
  parent: [AirlockGlass, Airlock]

- type: entity
  id: SunriseTestPolicyDirect
  parent: [Airlock, AirlockGlass]
""";

    private static void EnsureFloor(SharedMapSystem maps, ITileDefinitionManager tiles,
        Entity<MapGridComponent> grid, EntityCoordinates center, int radius, string floorId = "Plating")
    {
        var tile = new Tile(tiles[floorId].TileId);
        var origin = maps.CoordinatesToTile(grid.Owner, grid.Comp, center);
        for (var x = -radius; x <= radius; x++)
        for (var y = -radius; y <= radius; y++)
            maps.SetTile(grid.Owner, grid.Comp, origin + new Vector2i(x, y), tile);
    }

    /// <summary>
    /// Проверяет множественное наследование политик конверсии, защиту по предку и сохранение стеков/содержимого машин.
    /// </summary>
    [Test]
    public async Task ConversionPolicyHonorsInheritanceProtectionAndPreservesContentsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var conversion = server.System<WorldConversionSystem>();
        var map = await pair.CreateTestMap();

        var cases = new (string SourceId, string ExpectedId, bool Converted)[]
        {
            ("SunriseTestPolicyDirect", "SunriseTestPolicyDirectResult", true),
            ("SunriseTestPolicyPriorityAB", "SunriseTestPolicyGlassResult", true),
            ("SunriseTestPolicyPriorityBA", "SunriseTestPolicyGlassResult", true),
            ("SunriseTestPolicyNearException", "SunriseTestPolicyResult", true),
            ("SunriseTestPolicyNearProtection", "SunriseTestPolicyNearProtection", false),
            ("SunriseTestPolicyTieAB", "SunriseTestPolicyTieAB", false),
            ("SunriseTestPolicyTieBA", "SunriseTestPolicyTieBA", false),
        };

        var spawned = new List<(EntityUid Source, EntityCoordinates Coords, string ExpectedId, bool Converted)>();
        EntityUid protectedWall = default, ordinaryWall = default, steel = default, machine = default, patient = default;

        await server.WaitPost(() =>
        {
            EnsureFloor(maps, tiles, map.Grid, map.GridCoords, 3);
            foreach (var (sourceId, expectedId, converted) in cases)
            {
                var source = em.SpawnEntity(sourceId, map.GridCoords);
                conversion.ConvertArea(map.GridCoords, 2f, "SunriseTestMultipleConversionPolicy",
                    playEffect: false, ignoreChance: true);

                var existsAfter = !em.Deleted(source) && !em.IsQueuedForDeletion(source);
                Assert.That(existsAfter, Is.EqualTo(!converted), $"Источник {sourceId} обработан неверно.");
                var count = 0;
                var query = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                var toDelete = new List<EntityUid>();
                while (query.MoveNext(out var uid, out var metadata, out var transform))
                {
                    if (transform.GridUid == map.Grid.Owner && metadata.EntityPrototype?.ID == expectedId)
                    {
                        count++;
                        toDelete.Add(uid);
                    }
                }
                Assert.That(count, Is.EqualTo(1), $"Ожидался ровно 1 объект {expectedId} для {sourceId}.");
                foreach (var uid in toDelete)
                    em.DeleteEntity(uid);
            }

            var inheritCoords = new EntityCoordinates(map.Grid, new Vector2(0, 20));
            EnsureFloor(maps, tiles, map.Grid, inheritCoords, 3);
            protectedWall = em.SpawnEntity("SunriseTestProtectedConversionChild", inheritCoords);
            ordinaryWall = em.SpawnEntity("SunriseTestIndestructibleLookalike", inheritCoords.Offset(Vector2.UnitX));

            var contentsCoords = new EntityCoordinates(map.Grid, new Vector2(20, 20));
            EnsureFloor(maps, tiles, map.Grid, contentsCoords, 2);
            steel = em.SpawnEntity("SunriseTestConversionSteelLargeStack", contentsCoords);
            server.System<SharedStackSystem>().SetCount(steel, 37);
            machine = em.SpawnEntity("MedicalScanner", contentsCoords);
            patient = em.SpawnEntity("MobHuman", contentsCoords);
            var containers = server.System<SharedContainerSystem>();
            var container = containers.EnsureContainer<Container>(machine, "sunrise-test-patient");
            Assert.That(containers.Insert(patient, container), Is.True);
        });

        await pair.RunTicksSync(2);

        await server.WaitPost(() =>
        {
            conversion.ConvertArea(new EntityCoordinates(map.Grid, new Vector2(0, 20)), 3f, "SunriseTestConversionPolicy");
            conversion.ConvertArea(new EntityCoordinates(map.Grid, new Vector2(20, 20)), 2f, "ClockworkWorldConversion",
                playEffect: false);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(protectedWall), Is.True);
            Assert.That(em.EntityExists(ordinaryWall), Is.False);

            Assert.That(em.EntityExists(steel), Is.False);
            Assert.That(em.EntityExists(machine), Is.False);
            Assert.That(em.EntityExists(patient), Is.True);
            Assert.That(server.System<SharedContainerSystem>().IsEntityInContainer(patient), Is.False);

            var totalBrass = 0;
            var stacks = em.EntityQueryEnumerator<StackComponent, TransformComponent, MetaDataComponent>();
            while (stacks.MoveNext(out _, out var stack, out var xform, out var meta))
            {
                if (xform.GridUid == map.Grid.Owner && meta.EntityPrototype?.ID == "SheetBrass")
                    totalBrass += stack.Count;
            }
            Assert.That(totalBrass, Is.EqualTo(37));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет бюджет волны, очистку декалей с разреженными ID, конверсию изменённых перед фронтом тайлов и отмену.
    /// </summary>
    [Test]
    public async Task ConversionWaveRespectsBudgetChangedTilesAndCancellationTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var transform = server.System<SharedTransformSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        var steel = new Tile(((ContentTileDefinition) tiles["FloorSteel"]).TileId);
        var brass = ((ContentTileDefinition) tiles["FloorBrass"]).TileId;
        var replacement = new Tile(((ContentTileDefinition) tiles["FloorWood"]).TileId);
        var removed = new Vector2i(14, 0);
        var replaced = new Vector2i(13, 0);
        var builtAhead = new Vector2i(6, 1);
        var brassAhead = new Vector2i(7, 1);

        await server.WaitPost(() =>
        {
            for (var x = 0; x <= 14; x++)
            for (var y = 0; y < 4; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), steel);
            // Эти координаты попадают в просмотренный сектор до прихода фронта, но пока не требуют конверсии.
            maps.SetTile(map.Grid, builtAhead, Tile.Empty);
            maps.SetTile(map.Grid, brassAhead, new Tile(brass));

            conversion.StartStationConversionWave(
                map.MapId, transform.GetWorldPosition(map.Grid), "ClockworkWorldConversion", 0.6f);
        });

        await pair.RunSeconds(0.15f);

        await server.WaitPost(() =>
        {
            maps.SetTile(map.Grid, removed, Tile.Empty);
            maps.SetTile(map.Grid, replaced, replacement);
            maps.SetTile(map.Grid, builtAhead, replacement);
            maps.SetTile(map.Grid, brassAhead, replacement);
        });

        for (var i = 0; i < 40; i++)
        {
            await pair.RunTicksSync(3);
            var pending = false;
            await server.WaitAssertion(() => pending = conversion.HasPendingConversions);
            if (!pending)
                break;
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(conversion.HasPendingConversions, Is.False);
            Assert.That(maps.GetTileRef(map.Grid, removed).Tile.IsEmpty, Is.True);
            Assert.That(maps.GetTileRef(map.Grid, replaced).Tile.TypeId, Is.EqualTo(brass));
            Assert.That(maps.GetTileRef(map.Grid, builtAhead).Tile.TypeId, Is.EqualTo(brass));
            Assert.That(maps.GetTileRef(map.Grid, brassAhead).Tile.TypeId, Is.EqualTo(brass));
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile.TypeId, Is.EqualTo(brass));
        });

        await server.WaitPost(() =>
        {
            // На Delta ID декалей доходят до десятков тысяч даже в малонаселённом чанке.
            var floorBatch = new List<(Vector2i GridIndices, Tile Tile)>();
            for (var x = 0; x < 32; x++)
            for (var y = 0; y < 32; y++)
                floorBatch.Add((new Vector2i(x, y), steel));
            maps.SetTiles(map.Grid, floorBatch);
            var preserved = new Vector2i(15, 15);
            maps.SetTile(map.Grid, preserved, new Tile(brass));
            var chunks = server.System<ChunkEntitySystem>();
            var chunk = chunks.GetOrCreateChunk(map.Grid, Vector2i.Zero);
            var decalChunk = em.EnsureComponent<DecalChunkComponent>(chunk);
            const ushort firstId = 49163;
            const ushort lastId = firstId + 255;
            for (var i = 0; i < 256; i++)
            {
                decalChunk.Decals[(ushort)(firstId + i)] = new Decal
                {
                    Id = "Arrows",
                    Coordinates = new Vector2(i % 16 + 0.5f, i / 16 + 0.5f),
                };
            }
            decalChunk.MaxDecalId = lastId;
            decalChunk.FreeDecalIds = Enumerable.Range(0, firstId)
                .Select(id => (ushort)id).Reverse().ToList();

            conversion.StartStationConversionWave(
                map.MapId, transform.GetWorldPosition(map.Grid), "ClockworkWorldConversion", 0.35f);
            var written = 0;
            var largestBatch = 0;
            for (var pass = 0; pass < 256 && conversion.HasPendingConversions; pass++)
            {
                conversion.Update(1f);
                written += conversion.LastUpdateTileCount;
                largestBatch = Math.Max(largestBatch, conversion.LastUpdateLargestTileBatch);
            }
            Assert.That(conversion.HasPendingConversions, Is.False);
            Assert.That(written, Is.EqualTo(1023));
            Assert.That(largestBatch, Is.InRange(1, 256));
            foreach (var (indices, _) in floorBatch)
                Assert.That(maps.GetTileRef(map.Grid, indices).Tile.TypeId, Is.EqualTo(brass));
            Assert.That(decalChunk.Decals.Keys, Is.EquivalentTo(new[] { lastId }));
            Assert.That(decalChunk.FreeDecalIds, Is.Ordered.Descending);
            Assert.That(decalChunk.FreeDecalIds.Count, Is.EqualTo(lastId));
            Assert.That(decalChunk.FreeDecalIds, Does.Contain(firstId));

            var decals = server.System<DecalSystem>();
            Assert.That(decals.TryAddDecal("Arrows",
                new EntityCoordinates(map.Grid, new Vector2(0.5f)), out var recycled), Is.True);
            Assert.That(recycled.Id, Is.Zero);
            Assert.That(decals.RemoveDecals(map.Grid, Vector2i.Zero, [recycled.Id, lastId, lastId, 60000]),
                Is.EqualTo(2));
            Assert.That(em.HasComponent<DecalChunkComponent>(chunk), Is.False);

            maps.SetTile(map.Grid, Vector2i.Zero, steel);
            conversion.StartStationConversionWave(
                map.MapId, transform.GetWorldPosition(map.Grid), "ClockworkWorldConversion", 1f);
            conversion.ClearPendingConversions();
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(conversion.HasPendingConversions, Is.False);
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile, Is.EqualTo(steel));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет изоляцию нейтральной волны конверсии и отказ от эффектов при непринятой/остановленной волне.
    /// </summary>
    [Test]
    public async Task NeutralConversionWaveIsolatesCultPolicyAndEffectsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var steel = new Tile(((ContentTileDefinition) tiles["FloorSteel"]).TileId);
        var wood = ((ContentTileDefinition) tiles["FloorWood"]).TileId;
        EntityUid human = default, table = default, ruleUid = default;

        await server.WaitPost(() =>
        {
            maps.SetTile(map.Grid, Vector2i.Zero, steel);
            human = em.SpawnEntity("MobHuman", map.GridCoords);
            table = em.SpawnEntity("TableBrass", map.GridCoords);
            conversion.StartStationConversionWave(
                map.MapId, transform.GetWorldPosition(map.Grid),
                "SunriseTestNeutralWorldConversion", 0.35f, applyEntityEffects: true);
        });

        for (var i = 0; i < 40; i++)
        {
            await pair.RunTicksSync(3);
            var pending = false;
            await server.WaitAssertion(() => pending = conversion.HasPendingConversions);
            if (!pending)
                break;
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(conversion.HasPendingConversions, Is.False);
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile.TypeId, Is.EqualTo(wood));
            Assert.That(em.EntityExists(table), Is.True);
            Assert.That(em.GetComponent<MetaDataComponent>(table).EntityPrototype!.ID, Is.EqualTo("TableBrass"));
            Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(human), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(human), Is.False);
        });

        // Проверяем, что остановленная или чужая волна не применяет эффекты культа.
        await server.WaitPost(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleUid);
            var center = transform.ToMapCoordinates(map.GridCoords);
            Assert.That(conversion.TryStartWaveFromPrototype(center, "SunriseRatvarWave", radius: 4), Is.True);
            conversion.ClearPendingConversions();
            Assert.That(conversion.TryStartWave(center, "SunriseTestNeutralWorldConversion",
                new WorldConversionWaveSettings { Radius = 4, Duration = 0.6f, ApplyEntityEffects = true }), Is.True);
        });

        await RunWaveToCompletion(pair, conversion);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(human), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(human), Is.False);
        });

        await server.WaitPost(() =>
        {
            em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStoppedEvent());
            if (em.EntityExists(ruleUid))
            {
                server.System<GameTicker>().EndGameRule(ruleUid);
                em.DeleteEntity(ruleUid);
            }
        });

        await pair.CleanReturnAsync();
    }
}
