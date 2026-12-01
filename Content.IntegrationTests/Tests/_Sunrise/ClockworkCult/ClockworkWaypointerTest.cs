using Content.Client.Shuttles.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Waypointer;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkWaypointerTest
{
    private static readonly ProtoId<WaypointerPrototype> StationWaypointerId = "NTStationWaypointer";

    [Test]
    public async Task StationTargetResolutionChecksIffOnTheActualGrid()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var map = await pair.CreateTestMap();
        await pair.RunTicksSync(5);
        var client = pair.Client;
        var grid = client.EntMan.GetEntity(pair.Server.EntMan.GetNetEntity(map.Grid.Owner));
        await client.WaitPost(() =>
        {
            var em = client.EntMan;
            var station = em.SpawnEntity(null, Robust.Shared.Map.MapCoordinates.Nullspace);
            em.AddComponent<Content.Shared.Station.Components.StationDataComponent>(station);
            var overlay = new Content.Client.Waypointer.WaypointerOverlay();
            typeof(Content.Client.Waypointer.WaypointerOverlay)
                .GetField("_mainStationGrid", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(overlay, grid);
            var prototype = client.ProtoMan.Index(StationWaypointerId);
            foreach (var flags in new[] { IFFFlags.Hide, IFFFlags.Hide | IFFFlags.HideLabel, IFFFlags.HideLabel, IFFFlags.None })
            {
                em.RemoveComponent<IFFComponent>(grid);
                client.System<ShuttleSystem>().AddIFFFlag(grid, flags);
                var target = station;
                var skip = overlay.ShouldSkipTarget(ref target, prototype);
                Assert.That(target, Is.EqualTo(grid));
                Assert.That(skip, Is.EqualTo((flags & IFFFlags.Hide) != 0));
            }
            em.DeleteEntity(station);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(null, false)]
    [TestCase(IFFFlags.Hide, true)]
    [TestCase(IFFFlags.Hide | IFFFlags.HideLabel, true)]
    [TestCase(IFFFlags.HideLabel, false)]
    public async Task IffVisibilityReadsHideBitWithoutAddingComponents(IFFFlags? flags, bool expectedHidden)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var map = await pair.CreateTestMap();
        await pair.RunTicksSync(5);
        var client = pair.Client;
        var uid = client.EntMan.GetEntity(pair.Server.EntMan.GetNetEntity(map.Grid.Owner));
        await client.WaitPost(() =>
        {
            var em = client.EntMan;
            em.RemoveComponent<IFFComponent>(uid);
            if (flags is { } value)
                client.System<ShuttleSystem>().AddIFFFlag(uid, value);

            var hidden = new Content.Client.Waypointer.WaypointerOverlay().IsHiddenByIff(uid);
            Assert.That(hidden, Is.EqualTo(expectedHidden));
            Assert.That(em.HasComponent<IFFComponent>(uid), Is.EqualTo(flags.HasValue));
        });
        await pair.CleanReturnAsync();
    }
}
