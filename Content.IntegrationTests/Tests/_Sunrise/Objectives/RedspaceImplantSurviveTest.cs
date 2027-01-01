#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Actions;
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
        await RunScenario(
            (body, implant) =>
            {
                var actions = SEntMan.System<SharedActionsSystem>();
                var actionId = SEntMan.GetComponent<SubdermalImplantComponent>(implant).Action;
                var action = actions.GetAction(actionId);
                actions.PerformAction(body, action!.Value);
            },
            expectedProgress: 1f);
    }

    /// <summary>
    /// Если владелец погиб без ручной активации импланта (сработал TriggerOnMobstateChange -> DeleteOnTrigger),
    /// тело удаляется, а цель «выжить» не засчитывается.
    /// </summary>
    [Test]
    public async Task DeathTriggerWithoutActivationFailsSurviveObjective()
    {
        await RunScenario(
            (body, _) =>
            {
                var damageable = SEntMan.System<DamageableSystem>();
                var thresholds = SEntMan.System<MobThresholdSystem>();

                var deathThreshold = thresholds.GetThresholdForState(body, MobState.Dead);
                var deathDamage = new DamageSpecifier(SProtoMan.Index(BluntDamageTypeId), deathThreshold);
                damageable.SetDamage((body, SEntMan.GetComponent<DamageableComponent>(body)), deathDamage);
            },
            expectedProgress: 0f);
    }

    /// <summary>
    /// Создаёт персонажа с целью «выжить» и редспейс-имплантом, выполняет переданный сценарий и проверяет итог.
    /// </summary>
    private async Task RunScenario(Action<EntityUid, EntityUid> triggerAction, float expectedProgress)
    {
        var server = Pair.Server;
        var testMap = await Pair.CreateTestMap();

        EntityUid body = default;
        Entity<MindComponent> mind = default;
        EntityUid objective = default;
        EntityUid? implant = null;

        await server.WaitPost(() =>
        {
            var mindSystem = SEntMan.System<SharedMindSystem>();
            var implantSystem = SEntMan.System<SharedSubdermalImplantSystem>();

            body = SEntMan.SpawnEntity("MobHuman", testMap.GridCoords);
            mind = mindSystem.CreateMind(null, "Redspace Tester");
            mindSystem.TransferTo(mind, body, mind: mind);

            objective = SEntMan.SpawnEntity(SurviveObjective, MapCoordinates.Nullspace);
            mindSystem.AddObjective(mind, mind, objective);

            implant = implantSystem.AddImplant(body, RedspaceImplant);
        });

        await server.WaitAssertion(() =>
        {
            var objectives = SEntMan.System<SharedObjectivesSystem>();

            Assert.That(implant, Is.Not.Null);
            Assert.That(objectives.GetProgress(objective, mind), Is.EqualTo(1f));
        });

        await server.WaitPost(() => triggerAction(body, implant!.Value));

        // Имплант ставит тело в очередь на удаление, само удаление происходит в конце тика.
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var objectives = SEntMan.System<SharedObjectivesSystem>();

            Assert.That(SEntMan.Deleted(body), Is.True);
            Assert.That(objectives.GetProgress(objective, mind), Is.EqualTo(expectedProgress));
        });
    }
}
