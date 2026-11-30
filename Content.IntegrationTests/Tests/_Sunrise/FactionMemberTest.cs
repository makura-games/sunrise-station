using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared._Sunrise.FactionEquipment.Systems;
using Content.Shared.Damage;
using Content.Shared.Interaction.Events;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise;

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
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var em = server.EntMan;
            var factions = server.System<FactionMemberSystem>();
            var member = em.SpawnEntity(null, map.GridCoords);
            Assert.That(factions.RemoveFaction(member, CultFaction), Is.False);
            Assert.That(em.HasComponent<FactionMemberComponent>(member), Is.False);
            Assert.That(factions.AddFaction(member, CultFaction), Is.True);
            Assert.That(factions.AddFaction(member, CultFaction), Is.False);
            Assert.That(factions.AddFaction(member, CrewFaction), Is.True);
            Assert.That(factions.RemoveFaction(member, CultFaction), Is.True);
            Assert.That(em.GetComponent<FactionMemberComponent>(member).Factions,
                Is.EquivalentTo(new[] { CrewFaction }));
            Assert.That(factions.RemoveFaction(member, CultFaction), Is.False);
            Assert.That(factions.RemoveFaction(member, CrewFaction), Is.True);
            Assert.That(em.HasComponent<FactionMemberComponent>(member), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FriendlyAttackRestrictionWorksOnServerAndClient()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Server.WaitPost(() =>
            CheckAttackRestrictions(pair.Server.EntMan, pair.Server.System<FactionMemberSystem>()));
        await pair.Client.WaitPost(() =>
            CheckAttackRestrictions(pair.Client.EntMan, pair.Client.System<FactionMemberSystem>()));
        await pair.CleanReturnAsync();
    }

    private static void CheckAttackRestrictions(IEntityManager em, FactionMemberSystem factions)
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

        Assert.That(IsBlocked(ally), Is.True);
        Assert.That(IsBlocked(enemy), Is.False);
        Assert.That(IsBlocked(null), Is.False);
        em.GetComponent<FactionMemberComponent>(attacker).PreventFriendlyFire = false;
        Assert.That(IsBlocked(ally), Is.False);
        em.GetComponent<FactionMemberComponent>(attacker).PreventFriendlyFire = true;
        em.GetComponent<FactionMemberComponent>(ally).PreventFriendlyFire = false;
        Assert.That(IsBlocked(ally), Is.False);
        em.GetComponent<FactionMemberComponent>(ally).PreventFriendlyFire = true;
        weapon.Damage = new DamageSpecifier();
        Assert.That(IsBlocked(ally), Is.False);
        weapon.Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } };
        Assert.That(IsBlocked(ally), Is.True);
        factions.RemoveFaction(ally, CultFaction);
        Assert.That(IsBlocked(ally), Is.False);

        em.DeleteEntity(attacker);
        em.DeleteEntity(ally);
        em.DeleteEntity(enemy);
    }
}
