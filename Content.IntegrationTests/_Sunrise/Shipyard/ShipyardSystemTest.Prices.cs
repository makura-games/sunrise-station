using Content.Server.Cargo.Systems;
using Content.Shared._Sunrise.Shipyard.Prototypes;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests._Sunrise.Shipyard;

public sealed partial class ShipyardSystemTest
{
    [TestCase("SunriseSecurityShipPatrol")]
    [TestCase("SunriseSecurityShipAvangard")]
    [TestCase("SunriseSecurityShipArrow")]
    [TestCase("SunriseSecurityShipMosquitt")]
    [TestCase("SunriseSecurityShipShitcurity")]
    [TestCase("SunriseSecurityShipStargaze")]
    public async Task SecurityShuttleGunsAndHullDoNotRepayDiscountedPurchase(string vesselId)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var vessel = server.ResolveDependency<IPrototypeManager>().Index<ShipyardVesselPrototype>(vesselId);
        var loaded = false;
        var appraisal = 0d;
        var guns = 0d;

        await server.WaitPost(() =>
        {
            loaded = entities.System<MapLoaderSystem>().TryLoadGrid(map.MapId, vessel.GridPath, out var grid);
            if (loaded)
            {
                appraisal = entities.System<PricingSystem>().AppraiseGrid(grid!.Value.Owner);
                guns = entities.System<PricingSystem>().AppraiseGrid(grid.Value.Owner,
                    uid => entities.HasComponent<GunComponent>(uid));
            }
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(loaded, Is.True);
            Assert.That(appraisal, Is.GreaterThan(0));
            Assert.That(guns, Is.GreaterThan(0));
            var purchasePrice = (int) Math.Ceiling(vessel.Price * (1d - vessel.MaxDiscount));
            // Снятые пушки оцениваются вместе с батареями и боезапасом, оставшийся корпус — по правилам верфи.
            var hullRefund = Math.Round(purchasePrice * vessel.SellRate!.Value * (appraisal - guns) / appraisal);
            Assert.That(guns + hullRefund, Is.LessThan(purchasePrice), vesselId);
        });
        await pair.CleanReturnAsync();
    }
}
