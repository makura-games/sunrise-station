#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Consoles;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.Atmos;

/// <summary>
/// Новую консоль атмосферы каждый игрок получает целиком, а не дельтой к состоянию, которого у него нет.
/// </summary>
[TestOf(typeof(SharedAtmosMonitoringConsoleSystem))]
public sealed class AtmosMonitoringConsoleStateTest : GameTest
{
    private const string Console = "ComputerAtmosMonitoring";

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task EveryPlayerGetsTheFullState()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var console = SEntMan.SpawnEntity(Console, map.GridCoords);
            var component = SEntMan.GetComponent<AtmosMonitoringConsoleComponent>(console);
            var before = new GameTick(SGameTiming.CurTick.Value - 1);
            var after = new GameTick(SGameTiming.CurTick.Value + 1);

            for (var player = 1; player <= 2; player++)
            {
                Assert.That(GetState(component, before),
                    Is.Not.Null.And.Not.InstanceOf<IComponentDeltaState>(),
                    $"Player {player} has never seen the console");
            }

            Assert.That(GetState(component, after),
                Is.InstanceOf<IComponentDeltaState>(),
                "Whoever has the full state only needs the changes");
        });
    }

    private IComponentState? GetState(AtmosMonitoringConsoleComponent component, GameTick lastSeen)
    {
        return SEntMan.GetComponentState(SEntMan.EventBus, component, null, lastSeen);
    }
}
