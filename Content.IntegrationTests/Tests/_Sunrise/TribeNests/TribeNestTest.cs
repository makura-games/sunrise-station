#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Movement.Carrying;
using Content.Server._Sunrise.TribeNests;
using Content.Server.Ghost.Roles;
using Content.Shared.Examine;
using Content.Shared.Ghost.Roles;
using Content.Shared.Mobs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Sunrise.TribeNests;

/// <summary>
/// Кого забирает гнездо, когда откладывает яйца и когда они достаются призракам.
/// </summary>
[TestOf(typeof(TribeNestSystem))]
public sealed class TribeNestTest : TribeFixture
{
    private const string Member = "SunriseTribeNestTestMember";
    private const string Egg = "SunriseTribeNestTestEgg";
    private const string Nest = "SunriseTribeNestTestNest";
    private const string SlowNest = "SunriseTribeNestTestSlowNest";
    private const string SmallNest = "SunriseTribeNestTestSmallNest";
    private const string CrowdedNest = "SunriseTribeNestTestCrowdedNest";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: {Human}
  id: {Member}
  components:
  - type: TribeMember

- type: entity
  id: {Egg}
  components:
  - type: GhostRole
    raffle:
      settings: default
  - type: GhostRoleMobSpawner
    prototype: {Member}
  - type: TribeEgg

- type: entity
  id: {Nest}
  components:
  - type: BodyVault
  - type: TribeNest
    egg: {Egg}
    takeDelay: 2
    eggInterval: 0
    minPlayers: 0

- type: entity
  parent: {Nest}
  id: {SlowNest}
  components:
  - type: TribeNest
    bodiesPerEgg: 1
    takeDelay: 0
    eggInterval: 6

- type: entity
  parent: {Nest}
  id: {SmallNest}
  components:
  - type: TribeNest
    maxMembers: 1
    bodiesPerEgg: 1
    takeDelay: 0

- type: entity
  parent: {Nest}
  id: {CrowdedNest}
  components:
  - type: TribeNest
    maxMembers: 2
    minPlayers: 2
";

    [SidedDependency(Side.Server)] private readonly CarryingSystem _carrying = default!;
    [SidedDependency(Side.Server)] private readonly ExamineSystemShared _examine = default!;
    [SidedDependency(Side.Server)] private readonly GhostRoleSystem _ghostRole = default!;

    [Test]
    public async Task TwoBodiesBecomeOneEgg()
    {
        EntityUid nest = default;
        EntityUid first = default;
        EntityUid second = default;

        await Server.WaitAssertion(() =>
        {
            nest = SSpawnAtPosition(Nest, At(0, 0));
            first = SpawnBody(Human, 1, 0, MobState.Dead);
        });

        await RunServer(5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsInside(nest, first), Is.True);
            Assert.That(Find(Egg), Is.Empty, "One body is not enough for an egg");

            second = SpawnBody(Human, 0, 1, MobState.Critical);
        });

        // Время берётся с запасом: второе яйцо за те же тела появилось бы уже через секунду после первого.
        await RunServer(6f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsInside(nest, second), Is.True);
            Assert.That(Find(Egg), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task BodyCanBeDraggedAway()
    {
        EntityUid nest = default;
        EntityUid body = default;

        await Server.WaitAssertion(() =>
        {
            nest = SSpawnAtPosition(Nest, At(0, 0));
            body = SpawnBody(Human, 1, 0, MobState.Critical);
        });

        await RunServer(1.5f);
        await Server.WaitPost(() => MoveTo(body, 5, 0));

        await RunServer(3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsInside(nest, body), Is.False);
            MoveTo(body, 1, 0);
        });

        await RunServer(1.5f);
        await Server.WaitAssertion(() => Assert.That(IsInside(nest, body), Is.False, "The old countdown still runs"));

        await RunServer(2.5f);
        await Server.WaitAssertion(() => Assert.That(IsInside(nest, body), Is.True));
    }

    [Test]
    public async Task BodyInArmsCountsOnlyWhenLaidDown()
    {
        EntityUid nest = default;
        EntityUid carrier = default;
        EntityUid body = default;

        await Server.WaitAssertion(() =>
        {
            nest = SSpawnAtPosition(Nest, At(0, 0));
            carrier = SpawnBody(Human, 1, 0, MobState.Alive);
            body = SpawnBody(Human, 1, 0, MobState.Dead);
            Assert.That(_carrying.TryStartCarry(carrier, body), Is.True);
        });

        await RunServer(5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TransformComponent>(body).ParentUid, Is.EqualTo(carrier), "The nest robbed the carrier");
            Assert.That(SComp<TribeNestComponent>(nest).Offering, Is.Zero);

            Assert.That(_carrying.TryDropCarried(carrier), Is.True);
        });

        // Времени хватит, чтобы одно и то же тело засчиталось дважды.
        await RunServer(6f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsInside(nest, body), Is.True);
            Assert.That(SComp<TribeNestComponent>(nest).Offering, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task NestTakesOnlyTheFallen()
    {
        EntityUid nest = default;
        EntityUid healthy = default;
        EntityUid wounded = default;
        EntityUid woundedMember = default;
        EntityUid deadMember = default;
        EntityUid distant = default;

        await Server.WaitAssertion(() =>
        {
            nest = SSpawnAtPosition(Nest, At(0, 0));
            healthy = SpawnBody(Human, 1, 0, MobState.Alive);
            wounded = SpawnBody(Human, -1, 0, MobState.Critical);
            woundedMember = SpawnBody(Member, 0, 1, MobState.Critical);
            deadMember = SpawnBody(Member, 0, -1, MobState.Dead);
            distant = SpawnBody(Human, 3, 0, MobState.Dead);
        });

        await RunServer(7f);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(IsInside(nest, healthy), Is.False, "Healthy");
                Assert.That(IsInside(nest, wounded), Is.True, "Wounded");
                Assert.That(IsInside(nest, woundedMember), Is.False, "Wounded member of the tribe");
                Assert.That(IsInside(nest, deadMember), Is.True, "Dead member of the tribe");
                Assert.That(IsInside(nest, distant), Is.False, "Dead, but far away");
            }
        });
    }

    [Test]
    public async Task EggsComeOneAfterAnother()
    {
        EntityUid nest = default;
        EntityUid first = default;
        EntityUid second = default;

        await Server.WaitAssertion(() =>
        {
            nest = SSpawnAtPosition(SlowNest, At(0, 0));
            first = SpawnBody(Human, 1, 0, MobState.Dead);
            second = SpawnBody(Human, -1, 0, MobState.Dead);
        });

        await RunServer(5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsInside(nest, first) && IsInside(nest, second), Is.True);
            Assert.That(Find(Egg), Has.Count.EqualTo(1), "The nest has to rest between two eggs");
        });

        await RunServer(4f);
        await Server.WaitAssertion(() => Assert.That(Find(Egg), Has.Count.EqualTo(2), "The second body was forgotten"));
    }

    [Test]
    public async Task TribeDoesNotOutgrowItsNest()
    {
        var session = await Server.AddDummySession();

        await Server.WaitAssertion(() =>
        {
            SSpawnAtPosition(SmallNest, At(0, 0));
            SSpawnAtPosition(Egg, At(2, 0));
            SpawnBody(Human, 1, 0, MobState.Dead);
        });

        await RunServer(3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Find(Egg), Has.Count.EqualTo(1), "An egg takes the place of a future member");
            Assert.That(_ghostRole.Takeover(session, GetOpenRoles(Egg).Single().Identifier), Is.True);
        });

        await RunServer(2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Find(Egg), Is.Empty, "The only place in the tribe is taken");
            WoundTo(Find(Member).Single(), MobState.Dead);
        });

        await RunServer(2f);
        await Server.WaitAssertion(() => Assert.That(GetOpenRoles(Egg), Has.Length.EqualTo(1)));
    }

    [Test]
    public async Task EggsWaitForPlayersAndRoom()
    {
        await Server.WaitPost(() =>
        {
            SSpawnAtPosition(CrowdedNest, At(0, 0));
            SSpawnAtPosition(Egg, At(2, 0));
            SSpawnAtPosition(Egg, At(-2, 0));
            SSpawnAtPosition(Egg, At(0, 2));
        });
        var first = await Server.AddDummySession();

        await RunServer(2f);
        await Server.WaitAssertion(() => Assert.That(GetOpenRoles(Egg), Is.Empty));

        var second = await Server.AddDummySession();
        await RunServer(2f);
        await Server.WaitAssertion(() =>
        {
            var roles = GetOpenRoles(Egg);
            Assert.That(roles, Has.Length.EqualTo(2), "The tribe has room only for two");
            _ghostRole.Request(first, roles[0].Identifier);
        });

        await Server.RemoveDummySession(second);
        await RunServer(2f);
        await Server.WaitAssertion(() =>
        {
            var kinds = GetOpenRoles(Egg).Select(role => role.Kind);
            Assert.That(kinds, Is.EqualTo(new[] { GhostRoleKind.RaffleInProgress }), "Only the running raffle goes on");
        });

        await Server.RemoveDummySession(first);
        await RunServer(2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetOpenRoles(Egg), Is.Empty);
            Assert.That(Find(Egg), Has.Count.EqualTo(3), "Nobody took these eggs");
        });
    }

    [Test]
    public async Task OnlyTheTribeKnowsHowItGrows()
    {
        await Server.WaitAssertion(() =>
        {
            SSpawnAtPosition(Nest, At(0, 0));
            SpawnBody(Human, 1, 0, MobState.Critical);
        });

        await RunServer(4f);
        await Server.WaitAssertion(() =>
        {
            var nest = Find(Nest).Single();
            var stranger = _examine.GetExamineText(nest, SpawnBody(Human, 3, 0, MobState.Alive)).ToString();
            var member = _examine.GetExamineText(nest, SpawnBody(Member, 0, 3, MobState.Alive)).ToString();

            var victims = GetText("sunrise-tribe-nests-examine-bodies");
            var growth = GetText("sunrise-tribe-nests-examine-needed");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(stranger, Does.Contain(victims).And.Not.Contain(growth));
                Assert.That(member, Does.Contain(victims).And.Contain(growth));
            }
        });
    }

    private static string GetText(string key)
    {
        return FormattedMessage.RemoveMarkupPermissive(Loc.GetString(key, ("count", 1)));
    }
}
