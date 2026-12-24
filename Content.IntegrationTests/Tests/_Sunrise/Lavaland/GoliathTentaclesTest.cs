#nullable enable
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.TileAttacks;
using Content.Server.NPC.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Lavaland;

/// <summary>
/// Щупальца голиафа: когда он ими бьёт, кого они задевают и сколько после них лежит жертва.
/// </summary>
[TestOf(typeof(NPCUseActionOnTargetSystem))]
public sealed class GoliathTentaclesTest : ArenaFixture
{
    private const string Goliath = "SunriseMobLavalandGoliath";
    private const string Tentacles = "SunriseAttackGoliathTentacles";
    private const string Human = "MobHuman";

    private const float TentacleDamage = 12f;

    [SidedDependency(Side.Server)] private readonly NPCSystem _npc = default!;
    [SidedDependency(Side.Server)] private readonly NPCUseActionOnTargetSystem _npcAction = default!;

    [Test]
    public async Task GoliathStrikesFromAfar()
    {
        var session = await Server.AddDummySession();
        await Server.WaitAssertion(() =>
        {
            var human = SSpawnAtPosition(Human, At(0, 0));
            Assert.That(Server.PlayerMan.SetAttachedEntity(session, human), Is.True);
            SSpawnAtPosition(Goliath, At(0, 5));
        });

        var attacks = await RecordAttacks(6f);

        Assert.That(attacks, Has.Count.EqualTo(1), "The goliath has to rest between the attacks");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(attacks[0].Attack, Is.EqualTo(Tentacles));
            Assert.That(attacks[0].Centre, Is.EqualTo(Vector2i.Zero));
        }
    }

    [Test]
    public async Task TentaclesHitOnlyThoseWhoStay()
    {
        EntityUid victim = default;
        EntityUid runner = default;
        EntityUid kin = default;

        await Server.WaitAssertion(() =>
        {
            victim = SpawnMob(0, 0);
            runner = SpawnMob(1, 0);
            kin = SSpawnAtPosition(Goliath, At(-1, 0));
            _npc.SleepNPC(kin);

            Assert.That(_npcAction.TryUseTentacleAttack(SSpawnAtPosition(Goliath, At(0, 5)), victim), Is.True);
        });

        await RunSeconds(0.7f);
        await Server.WaitPost(() => MoveTo(runner, 1, 1));

        await RunSeconds(0.8f);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetDamage(victim), Is.EqualTo(TentacleDamage));
                Assert.That(IsDown(victim), Is.True);
                Assert.That(GetDamage(runner), Is.Zero, "There is no way to dodge");
                Assert.That(GetDamage(kin), Is.Zero, "Goliaths hurt each other");
            }
        });

        // Через полторы секунды после удара жертва ещё поднимается, а через три уже стоит
        await RunSeconds(1f);
        await Server.WaitAssertion(() => Assert.That(IsDown(victim), Is.True));

        await RunSeconds(1.5f);
        await Server.WaitAssertion(() => Assert.That(IsDown(victim), Is.False));
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void DeletedTargetIsLeftAlone()
    {
        var target = SpawnMob(0, 0);
        SDeleteNow(target);

        Assert.That(_npcAction.TryUseTentacleAttack(SSpawnAtPosition(Goliath, At(0, 5)), target), Is.False);
    }

    private bool IsDown(EntityUid uid)
    {
        return SEntMan.HasComponent<KnockedDownComponent>(uid);
    }
}
