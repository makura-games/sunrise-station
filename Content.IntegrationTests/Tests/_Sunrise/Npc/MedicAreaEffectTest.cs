using Content.Server._Sunrise.AreaEffects;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Npc;

[TestFixture]
public sealed class MedicAreaEffectTest
{
    private static readonly EntProtoId[] Medics =
    [
        "MobPirateT1Medic",
        "MobPirateT2Medic",
        "MobPirateT3Medic",
        "MobSovietT1Medic",
        "MobSovietT3Medic",
    ];

    [Test]
    public async Task MedicsLoadAndLoseHealingAuraInCriticalState()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var mobState = server.System<MobStateSystem>();
        var map = await pair.CreateTestMap();
        var spawned = new (EntProtoId Prototype, EntityUid Uid)[Medics.Length];

        await server.WaitAssertion(() =>
        {
            foreach (var prototype in Medics)
                Assert.That(server.ProtoMan.HasIndex<EntityPrototype>(prototype.Id), Is.True, prototype.Id);
        });

        await server.WaitPost(() =>
        {
            for (var i = 0; i < Medics.Length; i++)
                spawned[i] = (Medics[i], em.SpawnEntity(Medics[i].Id, map.GridCoords));
        });

        await server.WaitAssertion(() =>
        {
            foreach (var (prototype, uid) in spawned)
                Assert.That(em.GetComponent<AreaEffectComponent>(uid).Effects, Is.Not.Empty, prototype.Id);
        });

        await server.WaitPost(() =>
        {
            foreach (var (_, uid) in spawned)
                mobState.ChangeMobState(uid, MobState.Critical);
        });

        await server.WaitAssertion(() =>
        {
            foreach (var (prototype, uid) in spawned)
                Assert.That(em.HasComponent<AreaEffectComponent>(uid), Is.False, prototype.Id);
        });

        await pair.CleanReturnAsync();
    }
}
