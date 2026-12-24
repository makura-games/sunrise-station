#nullable enable
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Shared.NPC;
using Content.Shared.Vehicle.Systems;

namespace Content.IntegrationTests.Tests._Sunrise.NPC;

/// <summary>
/// Мобы спят вдали от игроков, но не рядом с тем, кто сидит в машине.
/// </summary>
public sealed class NpcSleepTest : SurfaceFixture
{
    private const string Animal = "SunriseMobLavalandBasilisk";

    /// <summary>
    /// За это время система точно проверит, кто рядом с мобом.
    /// </summary>
    private const float CheckTime = 6f;

    [SidedDependency(Side.Server)] private readonly VehicleSystem _vehicle = default!;

    [Test]
    public async Task AnimalNoticesADriver()
    {
        var driver = await AddPlayer(6, 10);
        var vehicle = await SpawnAtPosition(Vehicle, At(6, 10));
        var animal = await SpawnAtPosition(Animal, At(10, 10));
        await Server.WaitAssertion(() => Assert.That(_vehicle.TryEnter(vehicle, driver), Is.True));

        await RunServer(CheckTime);
        await Server.WaitAssertion(() =>
            Assert.That(
                SEntMan.HasComponent<ActiveNPCComponent>(animal),
                Is.True,
                "Animals must not sleep next to a driver"));

        await Server.WaitPost(() => MoveTo(vehicle, -10, -10));
        await RunServer(CheckTime);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<ActiveNPCComponent>(animal), Is.False, "Nobody is near anymore"));
    }
}
