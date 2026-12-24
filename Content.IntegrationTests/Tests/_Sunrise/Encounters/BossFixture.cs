#nullable enable
using Content.IntegrationTests.Tests._Sunrise.TileAttacks;
using Content.IntegrationTests.Tests.Helpers;
using Content.Server._Sunrise.Encounters;
using Content.Server.NPC.HTN;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Encounters;

/// <summary>
/// Общее для тестов боссов: босс, который сам никуда не ходит, начало боя с ним и машина для игрока.
/// </summary>
public abstract class BossFixture : ArenaFixture
{
    protected const string Boss = "SunriseBossTestBoss";
    protected const string Vehicle = "SunriseBossTestVehicle";

    [TestPrototypes]
    private const string BossPrototypes = @"
- type: htnCompound
  id: SunriseBossTestCompound
  branches:
  - tasks:
    - !type:HTNPrimitiveTask
      operator: !type:NoOperator

- type: entity
  id: SunriseBossTestBoss
  parent: SunriseArenaTestMob
  components:
  - type: MobThresholds
    thresholds:
      0: Alive
      1000: Dead
  - type: HTN
    rootTask:
      task: SunriseBossTestCompound
  - type: BossEncounter
    radius: 8
    wakeRadius: 4
    wakeDelay: 0.5
    wakeTime: 0.5
    healthPerExtra: 400
    outsideMargin: 2
    resetDelay: 2
    fullResetDelay: 5

- type: entity
  id: SunriseBossTestVehicle
  parent: SunriseArenaTestMob
  components:
  - type: Vehicle
    requiresHands: false
    transferDamage: false
  - type: ContainerVehicle
    containerId: driver
  - type: ContainerContainer
    containers:
      driver: !type:ContainerSlot
";

    /// <summary>
    /// Босс в середине пола, события боя которого записываются.
    /// </summary>
    protected EntityUid SpawnBoss(EntProtoId prototype)
    {
        var boss = SSpawnAtPosition(prototype, At(0, 0));
        SEntMan.EnsureComponent<TestListenerComponent>(boss);
        return boss;
    }

    /// <summary>
    /// Будит босса игроком в трёх тайлах от него и ждёт начала боя.
    /// </summary>
    protected async Task<(EntityUid Boss, EntityUid Player)> StartFight(EntProtoId prototype, ICommonSession session)
    {
        EntityUid boss = default, player = default;
        await Server.WaitAssertion(() =>
        {
            boss = SpawnBoss(prototype);
            player = SpawnPlayer(session, At(3, 0));
        });

        await WaitForState(boss, BossEncounterState.Fighting);
        return (boss, player);
    }

    protected Task WaitForState(EntityUid boss, BossEncounterState state)
    {
        return PoolManager.WaitUntil(Server, () => GetState(boss) == state);
    }

    protected BossEncounterState GetState(EntityUid boss)
    {
        return SComp<BossEncounterComponent>(boss).State;
    }

    protected bool IsAiEnabled(EntityUid boss)
    {
        return SComp<HTNComponent>(boss).Enabled;
    }
}
