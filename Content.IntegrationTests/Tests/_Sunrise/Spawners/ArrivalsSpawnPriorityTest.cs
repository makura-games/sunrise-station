using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Shuttles.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Content.Shared.Preferences;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._Sunrise.Spawners;

public sealed class ArrivalsSpawnPriorityTest : GameTest
{
    public override PoolSettings PoolSettings => new() { DummyTicker = false, Dirty = true };

    [Test]
    public async Task LateJoinRespectsCryosleepOnlyWhenAllowed()
    {
        await OverrideCVar(Side.Server, SunriseCCVars.ArrivalsSingleShuttle, true);
        await OverrideCVar(Side.Server, CCVars.ArrivalsShuttles, true);

        EntityUid station = default;
        EntityUid cryo = default;
        await Server.WaitPost(() =>
        {
            station = Server.System<StationSystem>().GetStations().Single();
            SEntMan.EnsureComponent<StationArrivalsComponent>(station);
            var grid = SComp<StationDataComponent>(station).Grids.Single();
            var coords = new EntityCoordinates(grid, SComp<MapGridComponent>(grid).LocalAABB.Center);
            cryo = SSpawnAtPosition("CryogenicSleepUnitSpawnerLateJoin", coords);
        });

        await OverrideCVar(Side.Server, SunriseCCVars.ArrivalsIgnoreSpawnPriority, true);
        var forcedArrival = await SpawnPassenger(SpawnPriorityPreference.Cryosleep);

        await OverrideCVar(Side.Server, SunriseCCVars.ArrivalsIgnoreSpawnPriority, false);
        var requestedArrival = await SpawnPassenger(SpawnPriorityPreference.Arrivals);
        var requestedCryo = await SpawnPassenger(SpawnPriorityPreference.Cryosleep);

        await Server.WaitAssertion(() =>
        {
            AssertOnShuttle(forcedArrival);
            AssertOnShuttle(requestedArrival);
            Assert.That(SComp<TransformComponent>(requestedCryo).ParentUid, Is.EqualTo(cryo));
        });

        async Task<EntityUid> SpawnPassenger(SpawnPriorityPreference preference)
        {
            EntityUid? passenger = null;
            await Server.WaitPost(() =>
            {
                var profile = HumanoidCharacterProfile.DefaultWithSpecies().WithSpawnPriorityPreference(preference);
                passenger = Server.System<StationSpawningSystem>().SpawnPlayerCharacterOnStation(
                    station, "Passenger", profile, spawnPointType: SpawnPointType.LateJoin);
            });

            Assert.That(passenger, Is.Not.Null);
            return passenger.Value;
        }

        void AssertOnShuttle(EntityUid passenger)
        {
            var grid = SComp<TransformComponent>(passenger).GridUid;
            Assert.That(STryComp<SunriseArrivalsShuttleComponent>(grid, out var shuttle), Is.True);
            Assert.That(shuttle.Station, Is.EqualTo(station));
            Assert.That(shuttle.Player, Is.EqualTo(passenger));
        }
    }
}
