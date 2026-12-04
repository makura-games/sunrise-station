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

        await server.WaitAssertion(() =>
        {
            foreach (var prototype in Medics)
            {
                Assert.That(server.ProtoMan.HasIndex<EntityPrototype>(prototype.Id), Is.True, prototype.Id);

                var medic = em.SpawnEntity(prototype.Id, map.GridCoords);
                Assert.That(em.GetComponent<AreaEffectComponent>(medic).Effects, Is.Not.Empty, prototype.Id);

                mobState.ChangeMobState(medic, MobState.Critical);
                Assert.That(em.HasComponent<AreaEffectComponent>(medic), Is.False, prototype.Id);
                em.DeleteEntity(medic);
            }
        });

        await pair.CleanReturnAsync();
    }
}
