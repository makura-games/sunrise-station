using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Spawners.Components;
using Content.Server.Spawners.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Spawners;

public sealed class ArrivalsSpawnPriorityTest : GameTest
{
    [Test]
    public async Task CryosleepPreferenceRespectsLiveSetting()
    {
        var map = await Pair.CreateTestMap();
        await OverrideCVar(Side.Server, SunriseCCVars.ArrivalsIgnoreSpawnPriority, true);
        EntityUid cryo = default;
        await Server.WaitAssertion(() =>
        {
            cryo = SSpawnAtPosition("CryogenicSleepUnitSpawner", map.GridCoords);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies()
                .WithSpawnPriorityPreference(SpawnPriorityPreference.Cryosleep);
            var request = new PlayerSpawningEvent("Passenger", profile, null, SpawnPointType.Job);
            Server.System<ContainerSpawnPointSystem>().HandlePlayerSpawning(request);
            Assert.That(request.SpawnResult, Is.Null);
        });

        await OverrideCVar(Side.Server, SunriseCCVars.ArrivalsIgnoreSpawnPriority, false);
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies()
                .WithSpawnPriorityPreference(SpawnPriorityPreference.Cryosleep);
            var request = new PlayerSpawningEvent("Passenger", profile, null, SpawnPointType.Job);
            Server.System<ContainerSpawnPointSystem>().HandlePlayerSpawning(request);
            Assert.That(request.SpawnResult, Is.Not.Null);
            Assert.That(SComp<TransformComponent>(request.SpawnResult.Value).ParentUid, Is.EqualTo(cryo));
        });
    }
}

public sealed class ArrivalsInRoundTest : GameTest
{
    public override PoolSettings PoolSettings => new() { DummyTicker = false, Dirty = true };

    [Test]
    public async Task LateJoinUsesRegularSpawnOrCryosleep()
    {
        var map = await Pair.CreateTestMap();
        EntityUid cryo = default;
        await OverrideCVar(Side.Server, SunriseCCVars.ArrivalsIgnoreSpawnPriority, true);
        await Server.WaitAssertion(() =>
        {
            cryo = SSpawnAtPosition("CryogenicSleepUnitSpawnerLateJoin", map.GridCoords);
            var markers = SEntMan.EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
            EntityUid marker = default;
            while (markers.MoveNext(out var uid, out var point, out _))
            {
                if (point.SpawnType == SpawnPointType.LateJoin)
                {
                    marker = uid;
                    break;
                }
            }

            Assert.That(marker.IsValid(), Is.True);
            var passenger = SpawnPassenger();
            Assert.That(SComp<TransformComponent>(passenger).Coordinates,
                Is.EqualTo(SComp<TransformComponent>(marker).Coordinates));
        });

        await OverrideCVar(Side.Server, SunriseCCVars.ArrivalsIgnoreSpawnPriority, false);
        await Server.WaitAssertion(() =>
        {
            var passenger = SpawnPassenger();
            Assert.That(SComp<TransformComponent>(passenger).ParentUid, Is.EqualTo(cryo));
        });
    }

    private EntityUid SpawnPassenger()
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies()
            .WithSpawnPriorityPreference(SpawnPriorityPreference.Cryosleep);
        var passenger = Server.System<StationSpawningSystem>().SpawnPlayerCharacterOnStation(
            null, "Passenger", profile, spawnPointType: SpawnPointType.LateJoin);
        Assert.That(passenger, Is.Not.Null);
        return passenger.Value;
    }

    [Test]
    public async Task IgnoringPreferencePreservesStationAiSpawn()
    {
        var map = await Pair.CreateTestMap();
        await OverrideCVar(Side.Server, SunriseCCVars.ArrivalsIgnoreSpawnPriority, true);
        await Server.WaitAssertion(() =>
        {
            var core = SSpawnAtPosition("PlayerStationAi", map.GridCoords);
            SSpawnAtPosition("CryogenicSleepUnitSpawnerLateJoin", map.GridCoords);
            var ai = Server.System<StationSpawningSystem>().SpawnPlayerCharacterOnStation(
                null, "StationAi", null, spawnPointType: SpawnPointType.Job);
            Assert.That(ai, Is.Not.Null);
            Assert.That(SComp<TransformComponent>(ai.Value).ParentUid, Is.EqualTo(core));
        });
    }
}
