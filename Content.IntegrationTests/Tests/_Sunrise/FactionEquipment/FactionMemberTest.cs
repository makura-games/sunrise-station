using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared._Sunrise.FactionEquipment.Systems;
using Content.Shared.Damage;
using Content.Shared.Interaction.Events;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.FactionEquipment;

[TestFixture]
public sealed class FactionMemberTest
{
    private static readonly ProtoId<NpcFactionPrototype> CultFaction = "ClockworkCult";
    private static readonly ProtoId<NpcFactionPrototype> CrewFaction = "NanoTrasen";

    [Test]
    public async Task RemovingMembershipPreservesOtherFactionsAndRemovesEmptyComponent()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var factions = server.System<FactionMemberSystem>();
        var map = await pair.CreateTestMap();
        EntityUid member = default;
        bool removeEmpty = true, hasCompAfterEmpty = true;
        bool addCult = false, addCultAgain = true, addCrew = false, removeCult = false;
        bool removeCultAgain = true, removeCrew = false;
        ProtoId<NpcFactionPrototype>[] remaining = [];

        await server.WaitPost(() =>
        {
            member = em.SpawnEntity(null, map.GridCoords);
            removeEmpty = factions.RemoveFaction(member, CultFaction);
            hasCompAfterEmpty = em.HasComponent<FactionMemberComponent>(member);

            addCult = factions.AddFaction(member, CultFaction);
            addCultAgain = factions.AddFaction(member, CultFaction);
            addCrew = factions.AddFaction(member, CrewFaction);
            removeCult = factions.RemoveFaction(member, CultFaction);
            remaining = [.. em.GetComponent<FactionMemberComponent>(member).Factions];

            removeCultAgain = factions.RemoveFaction(member, CultFaction);
            removeCrew = factions.RemoveFaction(member, CrewFaction);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(removeEmpty, Is.False);
            Assert.That(hasCompAfterEmpty, Is.False);
            Assert.That(addCult, Is.True);
            Assert.That(addCultAgain, Is.False);
            Assert.That(addCrew, Is.True);
            Assert.That(removeCult, Is.True);
            Assert.That(remaining, Is.EquivalentTo(new[] { CrewFaction }));
            Assert.That(removeCultAgain, Is.False);
            Assert.That(removeCrew, Is.True);
            Assert.That(em.HasComponent<FactionMemberComponent>(member), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FriendlyAttackRestrictionWorksOnServerAndClient()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var serverResults = new AttackRestrictionSnapshot();
        var clientResults = new AttackRestrictionSnapshot();

        await pair.Server.WaitPost(() =>
            serverResults = ExerciseAttackRestrictions(pair.Server.EntMan, pair.Server.System<FactionMemberSystem>()));
        await pair.Server.WaitAssertion(() => AssertSnapshot(serverResults));

        await pair.Client.WaitPost(() =>
            clientResults = ExerciseAttackRestrictions(pair.Client.EntMan, pair.Client.System<FactionMemberSystem>()));
        await pair.Client.WaitAssertion(() => AssertSnapshot(clientResults));

        await pair.CleanReturnAsync();
    }

    private static AttackRestrictionSnapshot ExerciseAttackRestrictions(IEntityManager em, FactionMemberSystem factions)
    {
        var attacker = em.SpawnEntity(null, MapCoordinates.Nullspace);
        var ally = em.SpawnEntity(null, MapCoordinates.Nullspace);
        var enemy = em.SpawnEntity(null, MapCoordinates.Nullspace);
        var weapon = em.AddComponent<MeleeWeaponComponent>(attacker);
        weapon.Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } };
        factions.AddFaction(attacker, CultFaction);
        factions.AddFaction(ally, CultFaction);
        factions.AddFaction(enemy, CrewFaction);

        bool IsBlocked(EntityUid? target)
        {
            var attempt = new AttackAttemptEvent(attacker, target, (attacker, weapon));
            em.EventBus.RaiseLocalEvent(attacker, attempt);
            return attempt.Cancelled;
        }

        var snapshot = new AttackRestrictionSnapshot();
        snapshot.BlockedAllyDefault = IsBlocked(ally);
        snapshot.BlockedEnemy = IsBlocked(enemy);
        snapshot.BlockedNull = IsBlocked(null);

        em.GetComponent<FactionMemberComponent>(attacker).PreventFriendlyFire = false;
        snapshot.BlockedAttackerOptOut = IsBlocked(ally);

        em.GetComponent<FactionMemberComponent>(attacker).PreventFriendlyFire = true;
        em.GetComponent<FactionMemberComponent>(ally).PreventFriendlyFire = false;
        snapshot.BlockedAllyOptOut = IsBlocked(ally);

        em.GetComponent<FactionMemberComponent>(ally).PreventFriendlyFire = true;
        weapon.Damage = new DamageSpecifier();
        snapshot.BlockedZeroDamage = IsBlocked(ally);

        weapon.Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } };
        snapshot.BlockedRestored = IsBlocked(ally);

        factions.RemoveFaction(ally, CultFaction);
        snapshot.BlockedAfterRemoval = IsBlocked(ally);

        em.DeleteEntity(attacker);
        em.DeleteEntity(ally);
        em.DeleteEntity(enemy);
        return snapshot;
    }

    private static void AssertSnapshot(AttackRestrictionSnapshot snapshot)
    {
        Assert.That(snapshot.BlockedAllyDefault, Is.True);
        Assert.That(snapshot.BlockedEnemy, Is.False);
        Assert.That(snapshot.BlockedNull, Is.False);
        Assert.That(snapshot.BlockedAttackerOptOut, Is.False);
        Assert.That(snapshot.BlockedAllyOptOut, Is.False);
        Assert.That(snapshot.BlockedZeroDamage, Is.False);
        Assert.That(snapshot.BlockedRestored, Is.True);
        Assert.That(snapshot.BlockedAfterRemoval, Is.False);
    }

    private struct AttackRestrictionSnapshot
    {
        public bool BlockedAllyDefault;
        public bool BlockedEnemy;
        public bool BlockedNull;
        public bool BlockedAttackerOptOut;
        public bool BlockedAllyOptOut;
        public bool BlockedZeroDamage;
        public bool BlockedRestored;
        public bool BlockedAfterRemoval;
    }
}
