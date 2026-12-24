#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.TileLayouts;
using Content.Server._Sunrise.TribeNests;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Systems;
using Content.Server.Ghost.Roles;
using Content.Shared._Sunrise.Weather;
using Content.Shared.Atmos;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Medical.SuitSensors;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Physics;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.TribeNests;

/// <summary>
/// Пеплоходцы и их лагерь: как вылупляются, чем дышат, кто им враг и что остаётся от гнезда.
/// </summary>
[TestOf(typeof(TribeNestSystem))]
public sealed class AshWalkerTest : TribeFixture
{
    private const string Nest = "SunriseAshWalkerNest";
    private const string OpenNest = "SunriseAshWalkerTestOpenNest";
    private const string Egg = "SunriseAshWalkerEgg";
    private const string Camp = "SunriseAshWalkerCamp";
    private const string Planet = "SunriseLavaland";

    private const float SightRange = 8f;

    private static readonly EntProtoId Walker = "SunriseMobAshWalker";
    private static readonly EntProtoId Uniform = "ClothingUniformJumpsuitGladiator";
    private static readonly EntProtoId AshStorm = "SunriseWeatherAshStorm";
    private static readonly ProtoId<JobPrototype> Job = "SunriseAshWalker";

    private static readonly EntProtoId[] Fauna =
    [
        "SunriseMobLavalandGoliath",
        "SunriseMobLavalandWatcher",
        "SunriseMobLavalandHivelord",
        "SunriseMobLavalandBasilisk",
        "SunriseMobLavalandLegion",
    ];

    private static readonly EntProtoId[] StationGuards = ["WeaponTurretNanoTrasen", "WeaponTurretAllHostile"];

    private static readonly Vector2i[] Directions = [Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right];

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: {Nest}
  id: {OpenNest}
  components:
  - type: TribeNest
    minPlayers: 0
";

    [SidedDependency(Side.Server)] private readonly AtmosphereSystem _atmosphere = default!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly GhostRoleSystem _ghostRole = default!;
    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly NpcFactionSystem _faction = default!;
    [SidedDependency(Side.Server)] private readonly RespiratorSystem _respirator = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _mind = default!;
    [SidedDependency(Side.Server)] private readonly SharedRoleSystem _role = default!;
    [SidedDependency(Side.Server)] private readonly TileLayoutSystem _layout = default!;
    [SidedDependency(Side.Server)] private readonly TurfSystem _turf = default!;
    [SidedDependency(Side.Server)] private readonly WeatherProtectionSystem _weatherProtection = default!;

    [Test]
    public async Task GhostHatchesIntoANative()
    {
        var session = await Server.AddDummySession();
        EntityUid nest = default;

        await Server.WaitPost(() =>
        {
            nest = SSpawnAtPosition(OpenNest, At(0, 0));
            SSpawnAtPosition(Egg, At(2, 0));
        });

        await RunServer(1f);
        await Server.WaitAssertion(() =>
        {
            var role = GetOpenRoles(Egg).Single();
            Assert.That(role.RolePrototypes.Item1, Has.Member(Job), "Role bans and playtime are checked by the job");
            Assert.That(_ghostRole.Takeover(session, role.Identifier), Is.True);
        });

        await RunServer(1f);
        await Server.WaitAssertion(() =>
        {
            var walker = session.AttachedEntity!.Value;
            Assert.That(_mind.TryGetMind(walker, out var mind, out _), Is.True);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(SComp<TribeMemberComponent>(walker).Nest, Is.EqualTo(nest));
                Assert.That(_role.MindIsAntagonist(mind), Is.False);
                Assert.That(_inventory.TryGetSlotEntity(walker, "back", out _), Is.True, "The walker has no spear");
                Assert.That(_inventory.TryGetSlotEntity(walker, "jumpsuit", out var garb), Is.True, "No clothes");
                Assert.That(SEntMan.HasComponent<SuitSensorComponent>(garb), Is.False, "The crew can track the walker");
                Assert.That(Find(Egg), Is.Empty, "The egg is still there");
            }
        });
    }

    [Test]
    public async Task BrokenNestReturnsTheFallen()
    {
        EntityUid nest = default;
        EntityUid dead = default;
        EntityUid wounded = default;
        EntityUid? uniform = default;

        await Server.WaitAssertion(() =>
        {
            nest = SSpawnAtPosition(Nest, At(0, 0));
            SSpawnAtPosition(Egg, At(0, 2));
            dead = SpawnBody(Human, 1, 0, MobState.Dead);
            wounded = SpawnBody(Human, -1, 0, MobState.Critical);
            Assert.That(_inventory.SpawnItemInSlot(wounded, "jumpsuit", Uniform, out uniform, force: true), Is.True);
        });

        await RunServer(14f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsInside(nest, dead) && IsInside(nest, wounded), Is.True);
            Assert.That(Find(Egg), Has.Count.EqualTo(2), "Two bodies are worth one more egg");

            Damage(nest, LethalDamage);
        });

        await Server.WaitRunTicks(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(nest), Is.True);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SComp<TransformComponent>(dead).ParentUid, Is.EqualTo(Ground.Owner));
                Assert.That(SComp<TransformComponent>(wounded).ParentUid, Is.EqualTo(Ground.Owner));
                Assert.That(SComp<MobStateComponent>(wounded).CurrentState, Is.EqualTo(MobState.Critical));

                _inventory.TryGetSlotEntity(wounded, "jumpsuit", out var worn);
                Assert.That(worn, Is.EqualTo(uniform), "The nest kept the clothes");

                var states = Find(Egg).Select(egg => SComp<TribeEggComponent>(egg).State);
                Assert.That(states, Is.All.EqualTo(TribeEggState.Cold));
            }
        });
    }

    [TestCase(true, Description = "Воздух планеты")]
    [TestCase(false, Description = "Воздух станции")]
    public async Task WalkerBreathesEverywhere(bool onPlanet)
    {
        EntityUid walker = default;
        EntityUid human = default;

        await Server.WaitPost(() =>
        {
            var air = onPlanet ? SProtoMan.Index<PlanetProfilePrototype>(Planet).Atmosphere : CreateStationAir();
            _atmosphere.SetMapAtmosphere(Ground, false, air);

            walker = SSpawnAtPosition(Walker, At(0, 0));
            human = SSpawnAtPosition(Human, At(2, 0));

            // Полный запас воздуха скрыл бы, что каждого вдоха чуть-чуть не хватает.
            _respirator.UpdateSaturation(walker, -5f);
            _respirator.UpdateSaturation(human, -5f);
        });

        await RunServer(30f);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_damageable.GetTotalDamage(walker), Is.EqualTo(FixedPoint2.Zero));
                Assert.That(_damageable.GetTotalDamage(human) > FixedPoint2.Zero, Is.EqualTo(onPlanet), "Human");
            }
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void StormDoesNotHurtTheWalker()
    {
        Assert.That(_weatherProtection.GetCoefficient(SSpawnAtPosition(Walker, At(0, 0)), AshStorm), Is.Zero);
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void StationTreatsTheWalkerAsAStranger()
    {
        var walker = SSpawnAtPosition(Walker, At(0, 0));

        using (Assert.EnterMultipleScope())
        {
            foreach (var guard in StationGuards)
            {
                var hostiles = _faction.GetNearbyHostiles(SSpawnAtPosition(guard, At(3, 0)), SightRange);
                Assert.That(hostiles, Has.Member(walker), guard.Id);
            }
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void FaunaIgnoresTheWalkerUntilAttacked()
    {
        var walker = SSpawnAtPosition(Walker, At(0, 0));
        var human = SSpawnAtPosition(Human, At(0, 3));

        using (Assert.EnterMultipleScope())
        {
            foreach (var id in Fauna)
            {
                var animal = SSpawnAtPosition(id, At(3, 0));
                var hostiles = _faction.GetNearbyHostiles(animal, SightRange).ToArray();
                Assert.That(hostiles, Has.Member(human), $"{id} ignores the crew");
                Assert.That(hostiles, Has.No.Member(walker), $"{id} hunts the tribe");

                Damage(animal, 1f, walker);
                hostiles = _faction.GetNearbyHostiles(animal, SightRange).ToArray();
                Assert.That(hostiles, Has.Member(walker), $"{id} does not strike back");
            }
        }
    }

    [Test]
    public async Task CampIsReadyForTheTribe()
    {
        await Server.WaitPost(() =>
            _layout.Place(Ground, Vector2i.Zero, SProtoMan.Index<TileLayoutPrototype>(Camp)));

        await RunServer(1f);
        await Server.WaitAssertion(() =>
        {
            var nest = Find(Nest).Single();
            var owners = Find(Egg).Select(egg => SComp<TribeEggComponent>(egg).Nest).ToArray();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(owners, Has.Length.EqualTo(3));
                Assert.That(owners, Is.All.EqualTo(nest), "The eggs are too far from the nest");
                Assert.That(CanWalk(new Vector2i(0, -10), GetTile(nest)), Is.True, "There is no way into the camp");
            }
        });
    }

    /// <summary>
    /// Можно ли снаружи дойти до тайла вплотную к цели.
    /// </summary>
    private bool CanWalk(Vector2i start, Vector2i target)
    {
        var visited = new HashSet<Vector2i> { start };
        var queue = new Queue<Vector2i>(visited);

        while (queue.TryDequeue(out var tile))
        {
            foreach (var direction in Directions)
            {
                var next = tile + direction;
                if (next == target)
                    return true;

                if (visited.Add(next) &&
                    _map.TryGetTileRef(Ground, Ground.Comp, next, out var tileRef) &&
                    !tileRef.Tile.IsEmpty &&
                    !_turf.IsTileBlocked(tileRef, CollisionGroup.MobMask))
                {
                    queue.Enqueue(next);
                }
            }
        }

        return false;
    }

    private static GasMixture CreateStationAir()
    {
        var moles = new float[Atmospherics.AdjustedNumberOfGases];
        moles[(int) Gas.Oxygen] = Atmospherics.OxygenMolesStandard;
        moles[(int) Gas.Nitrogen] = Atmospherics.NitrogenMolesStandard;
        return new GasMixture(moles, Atmospherics.T20C);
    }
}
