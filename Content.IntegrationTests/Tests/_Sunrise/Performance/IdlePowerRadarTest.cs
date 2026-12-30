using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Shared._Sunrise.AlwaysPoweredMap;
using Content.Shared.Shuttles.BUIStates;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Performance;

/// <summary>
/// Системы не работают вхолостую, но сразу отвечают на изменения.
/// </summary>
public sealed class IdlePowerRadarTest : GameTest
{
    [Test]
    public async Task AlwaysPoweredMapPowersReceivers()
    {
        var map = await Pair.CreateTestMap();
        EntityUid radar = default;

        await Server.WaitPost(() => radar = SEntMan.SpawnEntity("ComputerRadar", map.GridCoords));
        await Pair.RunTicksSync(5);
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.GetComponent<ApcPowerReceiverComponent>(radar).Powered, Is.False);
            SEntMan.AddComponent<AlwaysPoweredMapComponent>(map.MapUid);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.GetComponent<ApcPowerReceiverComponent>(radar).Powered, Is.True);
            SEntMan.RemoveComponent<AlwaysPoweredMapComponent>(map.MapUid);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<ApcPowerReceiverComponent>(radar).Powered, Is.False));
    }

    [Test]
    public async Task RadarUpdatesOnlyWhileOpen()
    {
        var map = await Pair.CreateTestMap();
        var ui = Server.System<UserInterfaceSystem>();
        EntityUid radar = default;
        EntityUid viewer = default;

        NavBoundUserInterfaceState GetState()
        {
            Assert.That(ui.TryGetUiState<NavBoundUserInterfaceState>(radar, RadarConsoleUiKey.Key, out var state), Is.True);
            return state!;
        }

        await Server.WaitPost(() =>
        {
            radar = SEntMan.SpawnEntity("ComputerRadar", map.GridCoords);
            viewer = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            // Без питания сервер не даёт открыть интерфейс радара.
            SEntMan.AddComponent<AlwaysPoweredMapComponent>(map.MapUid);
        });
        await Pair.RunTicksSync(5);

        NavBoundUserInterfaceState closed = null!;
        await Server.WaitPost(() => closed = GetState());
        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetState(), Is.SameAs(closed), "Закрытый радар не должен обновляться.");
            Assert.That(ui.TryOpenUi(radar, RadarConsoleUiKey.Key, viewer), Is.True);
        });

        NavBoundUserInterfaceState opened = null!;
        await Pair.RunTicksSync(1);
        await Server.WaitPost(() =>
        {
            opened = GetState();
            Assert.That(opened, Is.Not.SameAs(closed), "При открытии состояние обновляется сразу.");
        });
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() => Assert.That(GetState(), Is.Not.SameAs(opened)));
    }
}
