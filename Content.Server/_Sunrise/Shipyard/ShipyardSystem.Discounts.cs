using System.Linq;
using Content.Server._Sunrise.Shipyard.Components;
using Content.Shared._Sunrise.Shipyard;
using Content.Shared._Sunrise.Shipyard.BUI;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared._Sunrise.Shipyard.Prototypes;
using Content.Shared.Cargo.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.Shipyard;

public sealed partial class ShipyardSystem
{
    // Розыгрыш, резервирование и расходование общих разовых скидок верфи станции.
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>
    /// Возвращает предложения с актуальными ценами, при первом обращении создавая скидки этого раунда.
    /// </summary>
    public List<ShipyardVesselData> GetAvailableVessels(Entity<ShipyardConsoleComponent?> ent)
    {
        var result = new List<ShipyardVesselData>();
        if (!Resolve(ent, ref ent.Comp, false))
            return result;

        EnsureDiscountPool((ent.Owner, ent.Comp));
        foreach (var vessel in EnumerateVessels(ent.Comp))
        {
            var offer = GetDiscountOffer((ent.Owner, ent.Comp), vessel);
            var percent = offer?.Percent ?? 0;
            result.Add(new ShipyardVesselData(vessel, GetDiscountedPrice(vessel.Price, percent), vessel.Price,
                percent, GetSellRate(ent.Comp, vessel.ID), offer?.ReservedBy != null));
        }

        return result;
    }

    private IEnumerable<ShipyardVesselPrototype> EnumerateVessels(ShipyardConsoleComponent console)
    {
        var added = new HashSet<string>();
        foreach (var vessel in _prototype.EnumeratePrototypes<ShipyardVesselPrototype>())
        {
            if (vessel.Group == console.VesselGroup && vessel.Price > 0 && added.Add(vessel.ID))
                yield return vessel;
        }

        foreach (var vesselId in console.Vessels)
        {
            if (_prototype.TryIndex(vesselId, out var vessel) && vessel.Price > 0 && added.Add(vessel.ID))
                yield return vessel;
        }
    }

    private static ShipyardDiscountPoolKey GetDiscountPoolKey(ShipyardConsoleComponent console)
    {
        return new ShipyardDiscountPoolKey(console.VesselGroup, console.CurrencyStackType,
            console.CurrencyStackType != null ? (ProtoId<CargoAccountPrototype>?) null : console.Account);
    }

    private void EnsureDiscountPool(Entity<ShipyardConsoleComponent> ent)
    {
        if (ent.Comp.DiscountCount <= 0 || !float.IsFinite(ent.Comp.DiscountChance) || ent.Comp.DiscountChance <= 0 ||
            _station.GetOwningStation(ent) is not { } station)
            return;

        var discounts = EnsureComp<ShipyardDiscountsComponent>(station);
        var key = GetDiscountPoolKey(ent.Comp);
        if (discounts.Pools.ContainsKey(key))
            return;

        var offers = new Dictionary<ProtoId<ShipyardVesselPrototype>, ShipyardDiscountOffer>();
        discounts.Pools.Add(key, offers);
        var candidates = EnumerateVessels(ent.Comp)
            .Where(vessel => float.IsFinite(vessel.MaxDiscount) && vessel.MaxDiscount >= 0.01f)
            .OrderBy(vessel => vessel.ID, StringComparer.Ordinal).ToList();
        var attempts = Math.Min(ent.Comp.DiscountCount, candidates.Count);
        for (var i = 0; i < attempts; i++)
        {
            if (!_random.Prob(Math.Clamp(ent.Comp.DiscountChance, 0f, 1f)))
                continue;

            var index = _random.Next(candidates.Count);
            var vessel = candidates[index];
            candidates.RemoveAt(index);
            var maximum = (int) Math.Floor(Math.Clamp(vessel.MaxDiscount, 0f, 1f) * 100f);
            offers.Add(vessel.ID, new ShipyardDiscountOffer { Percent = _random.Next(1, maximum + 1) });
        }
    }

    private ShipyardDiscountOffer? GetDiscountOffer(Entity<ShipyardConsoleComponent> ent, ShipyardVesselPrototype vessel)
    {
        if (_station.GetOwningStation(ent) is not { } station ||
            !TryComp<ShipyardDiscountsComponent>(station, out var discounts) ||
            !discounts.Pools.TryGetValue(GetDiscountPoolKey(ent.Comp), out var offers) ||
            !offers.TryGetValue(vessel.ID, out var offer) || offer.Used)
            return null;

        return offer;
    }

    private static int GetDiscountedPrice(int price, int percent)
    {
        return (int) Math.Ceiling(price * ((100 - percent) / 100d));
    }

    private void UpdateDiscountPoolUis(EntityUid station, ShipyardDiscountPoolKey key)
    {
        var query = EntityQueryEnumerator<ShipyardConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (GetDiscountPoolKey(console) == key && _station.GetOwningStation(uid) == station &&
                _ui.IsUiOpen(uid, ShipyardConsoleUiKey.Key))
                UpdateUi((uid, console));
        }
    }

    private void FinishDiscountReservation(PendingShipyardPurchase purchase, bool used)
    {
        if (purchase.Discount is not { } offer)
            return;

        offer.Used = used;
        offer.ReservedBy = null;
        UpdateDiscountPoolUis(purchase.Station, purchase.DiscountPool);
    }
}
