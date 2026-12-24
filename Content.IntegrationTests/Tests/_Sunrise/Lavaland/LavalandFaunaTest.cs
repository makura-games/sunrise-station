#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.BodyVault;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityTable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Movement.Components;
using Content.Shared.Stunnable;
using Content.Shared.Tools.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Lavaland;

/// <summary>
/// Чем животные лавовой планеты опасны, что их ранит и что с них достаётся.
/// </summary>
public sealed class LavalandFaunaTest : SurfaceFixture
{
    private const string Legion = "SunriseMobLavalandLegion";
    private const string LegionSkull = "SunriseMobLavalandLegionSkull";
    private const string Watcher = "SunriseMobLavalandWatcher";
    private const string Human = "MobHuman";
    private const string Knife = "KitchenKnife";

    private const float HitDamage = 1f;

    /// <summary>
    /// Смертельно и для людей, и для животных, но ещё не разрывает их на части.
    /// </summary>
    private const float DeadlyDamage = 250f;

    private static readonly EntProtoId Diamond = "DiamondOre1";

    private static readonly EntProtoId[] Animals =
    [
        "SunriseMobLavalandGoliath",
        Watcher,
        "SunriseMobLavalandWatcherMagmawing",
        "SunriseMobLavalandWatcherIcewing",
        "SunriseMobLavalandHivelord",
        "SunriseMobLavalandBasilisk",
        Legion,
    ];

    private static readonly EntProtoId[] Offspring = ["SunriseMobLavalandHivelordBrood", LegionSkull];

    private static readonly ProtoId<EntityTablePrototype>[] Tables =
    [
        "SunriseLavalandFaunaNear",
        "SunriseLavalandFaunaMiddle",
        "SunriseLavalandFaunaDeep",
    ];

    private static readonly ProtoId<DamageTypePrototype>[] MiningDamage = ["Blunt", "Slash"];
    private static readonly ProtoId<DamageTypePrototype>[] GunDamage = ["Piercing", "Heat"];

    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly EntityTableSystem _entityTable = default!;
    [SidedDependency(Side.Server)] private readonly SharedGunSystem _gun = default!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interaction = default!;

    [Test]
    [RunOnSide(Side.Server)]
    public void HideProtectsOnlyFromGuns()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var id in Animals.Concat(Offspring))
            {
                var animal = SSpawnAtPosition(id, At(0, 0));
                foreach (var type in MiningDamage)
                {
                    Assert.That(Hit(animal, type), Is.EqualTo(HitDamage), $"{type} against {id}");
                }

                foreach (var type in GunDamage)
                {
                    Assert.That(Hit(animal, type), Is.LessThan(HitDamage), $"{type} against {id}");
                }
            }
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void EveryRollIsOneAnimal()
    {
        foreach (var table in Tables)
        {
            for (var i = 0; i < 100; i++)
            {
                var spawns = _entityTable.GetSpawns(SProtoMan.Index(table)).ToArray();
                Assert.That(spawns, Has.Length.EqualTo(1), table.Id);
                Assert.That(Animals, Has.Member(spawns[0]), table.Id);
            }
        }
    }

    [TestCase(
        "SunriseMobLavalandGoliath",
        "FoodMeatGoliath",
        "FoodMeatGoliath",
        "FoodMeatGoliath",
        "MaterialGoliathHide1")]
    [TestCase("SunriseMobLavalandHivelord", "SunriseFoodHivelordRemains")]
    [TestCase(Legion, "SunriseLegionCore")]
    public async Task ButcheringGivesNothingExtra(string animal, params string[] loot)
    {
        var hunter = await AddPlayer(1, 0);
        EntityUid knife = default;

        await Server.WaitAssertion(() =>
        {
            var body = SSpawnAtPosition(animal, At(0, 0));
            Damage(body, DeadlyDamage);

            knife = SSpawnAtPosition(Knife, At(1, 0));
            Assert.That(_hands.TryPickupAnyHand(hunter, knife), Is.True);
            Assert.That(_interaction.InteractUsing(hunter, knife, body, At(0, 0)), Is.True);
        });

        await RunServer(5f);
        await Server.WaitAssertion(() =>
        {
            // Органы выпадают из любого животного
            var items = SEntMan.AllEntities<ItemComponent>()
                .Where(item => item.Owner != knife && !SEntMan.HasComponent<OrganComponent>(item))
                .Where(item => SComp<TransformComponent>(item).MapUid == Ground.Owner)
                .Select(item => SComp<MetaDataComponent>(item).EntityPrototype!.ID);

            Assert.That(items, Is.EquivalentTo(loot));
        });
    }

    /// <summary>
    /// Гнёзда плодят животных без конца, поэтому алмаз с туши должен оставаться редкой удачей.
    /// </summary>
    [Test]
    [RunOnSide(Side.Server)]
    public void NoAnimalAlwaysHasADiamond()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var id in Animals)
            {
                var loot = SComp<ToolRefinableComponent>(SSpawnAtPosition(id, At(0, 0))).RefineResult;
                var diamonds = loot.Where(entry => entry.PrototypeId == Diamond);
                Assert.That(diamonds.Any(entry => entry.SpawnProbability >= 1f), Is.False, id.Id);
            }
        }
    }

    [Test]
    public async Task WatcherBoltOnlySlowsDown()
    {
        EntityUid victim = default;
        EntityUid bystander = default;

        await Server.WaitAssertion(() =>
        {
            victim = SSpawnAtPosition(Human, At(4, 0));
            bystander = SSpawnAtPosition(Human, At(4, 6));

            var watcher = SEntity<GunComponent>(SSpawnAtPosition(Watcher, At(0, 0)));
            Assert.That(_gun.AttemptShoot(watcher, watcher, At(4, 0), victim), Is.True);
        });

        await RunServer(1f);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetSpeed(victim), Is.LessThan(GetSpeed(bystander)));
                Assert.That(SEntMan.HasComponent<KnockedDownComponent>(victim), Is.False);
            }
        });
    }

    /// <summary>
    /// Черепа рассыпаются сами, поэтому даже легион, который бросает их без остановки, не завалит ими поверхность.
    /// </summary>
    [Test]
    public async Task LegionKeepsFewSkulls()
    {
        Entity<GunComponent> legion = default;
        await Server.WaitPost(() => legion = SEntity<GunComponent>(SSpawnAtPosition(Legion, At(0, 0))));

        var most = 0;
        for (var i = Pair.SecondsToTicks(14f); i > 0; i--)
        {
            await Server.WaitPost(() =>
            {
                _gun.AttemptShoot(legion, legion, At(5, 0));
                most = Math.Max(most, Find(LegionSkull).Count);
            });
            await Server.WaitRunTicks(1);
        }

        Assert.That(most, Is.InRange(1, 3));
    }

    [Test]
    [TestOf(typeof(BodySwallowSystem))]
    [TestOf(typeof(BodyVaultRoomPrecondition))]
    public async Task LegionHoldsTheFallenUntilItDies()
    {
        // Без игроков поблизости животные спят
        await AddPlayer(10, 0);
        EntityUid legion = default;
        EntityUid body = default;

        await Server.WaitPost(() =>
        {
            body = SSpawnAtPosition(Human, At(1, 0));
            Damage(body, DeadlyDamage);
            legion = SSpawnAtPosition(Legion, At(0, 0));
        });

        await PoolManager.WaitUntil(Server, () => SComp<TransformComponent>(body).ParentUid == legion);

        await Server.WaitAssertion(() =>
        {
            Damage(legion, DeadlyDamage);
            Assert.That(SComp<TransformComponent>(body).ParentUid, Is.EqualTo(Ground.Owner));
        });
    }

    private float Hit(EntityUid target, ProtoId<DamageTypePrototype> type)
    {
        var damage = new DamageSpecifier(SProtoMan.Index(type), HitDamage);
        return _damageable.ChangeDamage(target, damage, ignoreVariance: true).GetTotal().Float();
    }

    private float GetSpeed(EntityUid uid)
    {
        return SComp<MovementSpeedModifierComponent>(uid).CurrentSprintSpeed;
    }
}
