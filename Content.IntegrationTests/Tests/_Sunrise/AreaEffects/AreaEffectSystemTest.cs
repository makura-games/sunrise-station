using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.AreaEffects;
using Content.Shared._Sunrise.AreaEffects;
using Content.Shared._Sunrise.EntityEffects.Effects;
using Content.Shared._Sunrise.EntityEffects.Effects.Damage;
using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects.Damage;
using Content.Shared.EntityEffects.Effects.EntitySpawning;
using Content.Shared.Explosion.Components;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.AreaEffects;

[TestFixture]
public sealed class AreaEffectSystemTest
{
    private static readonly ProtoId<TagPrototype> AreaMarkerTag = "Cigarette";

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
        """;

    /// <summary>Квадратная расчистка соблюдает фильтры, сохраняет материалы и убирает появившиеся каркасы.</summary>
    [Test]
    public async Task DismantleAreaPreservesDropsAndRespectsFilters()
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
            SunriseTestHelpers.EnsureFloor(maps, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 4, "Plating");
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
            while (stacks.MoveNext(out _, out var stack, out _, out var xform))
            {
                if (xform.MapID == map.MapId && stack.StackTypeId.Id == "Steel")
                    steel += stack.Count;
            }
            Assert.That(steel, Is.GreaterThan(0));

            var remaining = new HashSet<EntityUid>();
            server.System<AreaEffectSystem>()
                .CollectTargets(em.GetComponent<TransformComponent>(source).Coordinates, targets, remaining);
            foreach (var uid in remaining)
            {
                if (uid == protectedWall || em.HasComponent<ItemComponent>(uid) ||
                    em.HasComponent<MobStateComponent>(uid) ||
                    !em.TryGetComponent<FixturesComponent>(uid, out var fixtures))
                    continue;
                Assert.That(fixtures.Fixtures.Values.Any(f => f.Hard && f.CollisionLayer != 0), Is.False,
                    "После расчистки остался блокирующий каркас.");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AutomaticAuraHealsOnlyMatchingTargetsInRange()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var damage = server.System<DamageableSystem>();
        var map = await pair.CreateTestMap();
        EntityUid source = default, target = default, outside = default;

        await server.WaitPost(() =>
        {
            source = SpawnDamagedTarget(em, damage, map.GridCoords);
            target = SpawnDamagedTarget(em, damage, map.GridCoords);
            outside = SpawnDamagedTarget(em, damage, map.GridCoords.Offset(new Vector2(20, 0)));
            var aura = em.AddComponent<AreaEffectComponent>(source);
            aura.Targeting.Radius = 2;
            aura.Targeting.IncludeSource = false;
            aura.Targeting.Whitelist = new EntityWhitelist { Components = ["Injurable"] };
            aura.Effects = [new HealthChange { Damage = new DamageSpecifier { DamageDict = { ["Slash"] = -5 } } }];
        });

        // Ждём первого автоматического тика ауры (интервал по умолчанию ~2с).
        await pair.RunSeconds(2.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(GetDamage(em, damage, target, "Slash"), Is.LessThan(50));
            Assert.That(GetDamage(em, damage, source, "Slash"), Is.EqualTo(50));
            Assert.That(GetDamage(em, damage, outside, "Slash"), Is.EqualTo(50));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ManualPulseSupportsMultiplePriorityHealingEffectsAndRejectsNegativeRadius()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var healing = server.System<AreaEffectSystem>();
        var damage = server.System<DamageableSystem>();
        var map = await pair.CreateTestMap();
        EntityUid source = default, target = default, outside = default;
        var pulseApplied = false;
        var negativePulseApplied = true;

        await server.WaitPost(() =>
        {
            source = SpawnDamagedTarget(em, damage, map.GridCoords);
            target = SpawnDamagedTarget(em, damage, map.GridCoords);
            outside = SpawnDamagedTarget(em, damage, map.GridCoords.Offset(new Vector2(20, 0)));
            var aura = em.AddComponent<AreaEffectComponent>(source);
            aura.Automatic = false;
            aura.Targeting.Radius = 2;
            aura.Targeting.IncludeSource = false;
            aura.Targeting.Whitelist = new EntityWhitelist { Components = ["Injurable"] };
            aura.Effects =
            [
                new SunrisePriorityHealing { Amount = 3, Types = ["Slash"] },
                new SunrisePriorityHealing { Amount = 100, Types = ["Slash"] },
                new SunrisePriorityHealing { Amount = 2, Types = ["Heat"] },
                new SunrisePriorityHealing { Amount = 4, Types = ["Shock"] },
            ];
            pulseApplied = healing.TryPulse((source, aura));
            negativePulseApplied = healing.TryPulse((source, aura), radius: -1);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(pulseApplied, Is.True);
            Assert.That(negativePulseApplied, Is.False);
            Assert.That(GetDamage(em, damage, target, "Slash"), Is.Zero);
            Assert.That(GetDamage(em, damage, target, "Heat"), Is.EqualTo(8));
            Assert.That(GetDamage(em, damage, target, "Shock"), Is.EqualTo(6));
            Assert.That(GetDamage(em, damage, source, "Slash"), Is.EqualTo(50));
            Assert.That(GetDamage(em, damage, outside, "Slash"), Is.EqualTo(50));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AreaEntityEffectWorksWithoutAreaComponentOrDamageableTarget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid marker = default, origin = default;

        await server.WaitPost(() =>
        {
            marker = em.SpawnEntity(null, map.GridCoords);
            server.System<TagSystem>().AddTag(marker, AreaMarkerTag);
            origin = em.SpawnEntity(null, map.GridCoords);
            server.System<SharedEntityEffectsSystem>().TryApplyEffect(origin, new SunriseAreaEffect
            {
                Targets = new AreaEffectTargeting
                {
                    Radius = 2,
                    Whitelist = new EntityWhitelist { Tags = ["Cigarette"] },
                },
                Effects = [new SpawnEntity { Entity = "Paper" }],
            }, user: origin);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<DamageableComponent>(marker), Is.False);
            Assert.That(em.HasComponent<AreaEffectComponent>(origin), Is.False);
            Assert.That(server.System<EntityLookupSystem>().GetEntitiesInRange(map.GridCoords, 2)
                .Count(uid => em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "Paper"), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid SpawnDamagedTarget(IEntityManager em, DamageableSystem damage, EntityCoordinates coordinates)
    {
        var uid = em.SpawnEntity(null, coordinates);
        em.AddComponent<DamageableComponent>(uid);
        em.AddComponent<InjurableComponent>(uid);
        damage.TryChangeDamage(uid,
            new DamageSpecifier { DamageDict = { ["Slash"] = 50, ["Heat"] = 10, ["Shock"] = 10 } },
            ignoreResistances: true, ignoreVariance: true);
        return uid;
    }

    private static int GetDamage(IEntityManager em, DamageableSystem damage, EntityUid uid, string type)
    {
        return damage.GetPositiveDamage((uid, em.GetComponent<DamageableComponent>(uid)))
            .DamageDict.GetValueOrDefault(type).Int();
    }
}
