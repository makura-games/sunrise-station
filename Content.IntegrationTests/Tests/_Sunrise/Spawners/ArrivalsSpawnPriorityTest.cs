using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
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
            var request = new PlayerSpawningEvent("Passenger", profile, null);
            Server.System<ContainerSpawnPointSystem>().HandlePlayerSpawning(request);
            Assert.That(request.SpawnResult, Is.Null);
        });

        await OverrideCVar(Side.Server, SunriseCCVars.ArrivalsIgnoreSpawnPriority, false);
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies()
                .WithSpawnPriorityPreference(SpawnPriorityPreference.Cryosleep);
            var request = new PlayerSpawningEvent("Passenger", profile, null);
            Server.System<ContainerSpawnPointSystem>().HandlePlayerSpawning(request);
            Assert.That(request.SpawnResult, Is.Not.Null);
            Assert.That(SComp<TransformComponent>(request.SpawnResult.Value).ParentUid, Is.EqualTo(cryo));
        });
    }

    [Test]
    public async Task IgnoringPreferencePreservesStationAiSpawn()
    {
        var map = await Pair.CreateTestMap();
        await OverrideCVar(Side.Server, SunriseCCVars.ArrivalsIgnoreSpawnPriority, true);
        await Server.WaitAssertion(() =>
        {
            var core = SSpawnAtPosition("PlayerStationAi", map.GridCoords);
            var request = new PlayerSpawningEvent("StationAi", null, null);
            Server.System<ContainerSpawnPointSystem>().HandlePlayerSpawning(request);
            Assert.That(request.SpawnResult, Is.Not.Null);
            Assert.That(SComp<TransformComponent>(request.SpawnResult.Value).ParentUid, Is.EqualTo(core));
        });
    }
}
