#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.Store.Conditions;
using Content.Server.Store.Systems;
using Content.Shared.Store.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Store;

/// <summary>
/// Снаряжение для планеты в тикет-автоматах: станция в космосе не должна о нём знать.
/// </summary>
[TestOf(typeof(StoreOnPlanetCondition))]
public sealed class StoreOnPlanetTest : PlanetGearFixture
{
    private static readonly string[] PlanetListings =
    [
        "SunriseVendorCoreStabilizer",
        "SunriseVendorFultonMedevac",
        "SunriseVendorGuestKit",
        "SunriseVendorJaunter",
        "SunriseVendorShelterCapsule",
        "SunriseVendorStormRadio",
        "SunriseVendorVentPinpointer",
    ];

    [SidedDependency(Side.Server)] private readonly StoreSystem _store = default!;

    [TestCase("VendingMachineSalvageTicket")]
    [TestCase("VendingMachineMiningTicket")]
    public async Task PlanetGoodsNeedThePlanet(string vendor)
    {
        var space = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            StartPlanet(PlainStation, out var hull);

            var onPlanet = GetListings(vendor, OnTile(hull, Vector2i.One));
            var inSpace = GetListings(vendor, space.GridCoords);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(inSpace, Is.Not.Empty.And.SubsetOf(onPlanet));
                Assert.That(onPlanet.Except(inSpace), Is.SupersetOf(PlanetListings));
            }
        });
    }

    private HashSet<string> GetListings(string vendor, EntityCoordinates coordinates)
    {
        var uid = SSpawnAtPosition(vendor, coordinates);
        return _store.GetAvailableListings(uid, uid, SComp<StoreComponent>(uid))
            .Select(listing => listing.ID)
            .ToHashSet();
    }
}
