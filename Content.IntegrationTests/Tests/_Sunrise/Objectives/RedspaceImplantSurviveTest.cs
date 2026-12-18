#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Objectives.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Sunrise.Objectives;

[TestFixture]
public sealed class RedspaceImplantSurviveTest : GameTest
{
    private const string SurviveObjective = "NinjaSurviveObjective";
    private const string RedspaceImplant = "RedspaceImplant";
    private static readonly ProtoId<DamageTypePrototype> BluntDamageTypeId = "Blunt";

    /// <summary>
    /// Когда игрок сам активирует редспейс-имплант, тело удаляется, но цель «выжить» должна быть выполнена.
    /// </summary>
    [Test]
    public async Task ActivatingRedspaceImplantCompletesSurviveObjective()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();

        EntityUid body = default;
        Entity<MindComponent> mind = default;
        EntityUid objective = default;
        EntityUid? implant = null;

        await server.WaitPost(() =>
        {
            (body, mind, objective, implant) = Setup(entMan, testMap);
        });

        await server.WaitAssertion(() =>
        {
            var objectives = entMan.System<SharedObjectivesSystem>();

            Assert.That(implant, Is.Not.Null);
            // Пока персонаж жив, цель выполнена.
            Assert.That(objectives.GetProgress(objective, mind), Is.EqualTo(1f));
        });

        await server.WaitPost(() =>
        {
            var activate = new ActivateImplantEvent { Performer = body };
            entMan.EventBus.RaiseLocalEvent(implant!.Value, activate);
        });

        // Имплант ставит тело в очередь на удаление, само удаление происходит в конце тика.
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var objectives = entMan.System<SharedObjectivesSystem>();

            // Владелец удалён, но цель остаётся выполненной.
            Assert.That(entMan.Deleted(body), Is.True);
            Assert.That(objectives.GetProgress(objective, mind), Is.EqualTo(1f));
        });
    }

    /// <summary>
    /// Если владелец погиб без ручной активации импланта (сработал TriggerOnMobstateChange -> DeleteOnTrigger),
    /// тело удаляется, а цель «выжить» не засчитывается.
    /// </summary>
    [Test]
    public async Task DeathTriggerWithoutActivationFailsSurviveObjective()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var testMap = await Pair.CreateTestMap();

        EntityUid body = default;
        Entity<MindComponent> mind = default;
        EntityUid objective = default;
        EntityUid? implant = null;

        await server.WaitPost(() =>
        {
            (body, mind, objective, implant) = Setup(entMan, testMap);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(implant, Is.Not.Null);
        });

        await server.WaitPost(() =>
        {
            var damageableSystem = entMan.System<DamageableSystem>();
            var mobThresholdsSystem = entMan.System<MobThresholdSystem>();

            var deathThreshold = mobThresholdsSystem.GetThresholdForState(body, MobState.Dead);
            var deathDamage = new DamageSpecifier(protoMan.Index(BluntDamageTypeId), deathThreshold);
            damageableSystem.SetDamage((body, entMan.GetComponent<DamageableComponent>(body)), deathDamage);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var objectives = entMan.System<SharedObjectivesSystem>();

            Assert.That(entMan.Deleted(body), Is.True);
            Assert.That(objectives.GetProgress(objective, mind), Is.EqualTo(0f));
        });
    }

    /// <summary>
    /// Создаёт человека с разумом, цель «выжить» и редспейс-имплант в теле.
    /// </summary>
    private static (EntityUid Body, Entity<MindComponent> Mind, EntityUid Objective, EntityUid? Implant) Setup(
        IEntityManager entMan,
        TestMapData testMap)
    {
        var mindSystem = entMan.System<SharedMindSystem>();
        var implantSystem = entMan.System<SharedSubdermalImplantSystem>();

        var body = entMan.SpawnEntity("MobHuman", testMap.GridCoords);
        var mind = mindSystem.CreateMind(null, "Redspace Tester");
        mindSystem.TransferTo(mind, body, mind: mind);

        var objective = entMan.SpawnEntity(SurviveObjective, MapCoordinates.Nullspace);

        var implant = implantSystem.AddImplant(body, RedspaceImplant);
        return (body, mind, objective, implant);
    }
}
