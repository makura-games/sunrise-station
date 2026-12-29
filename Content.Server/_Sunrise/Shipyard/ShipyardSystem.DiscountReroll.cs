using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._Sunrise.Shipyard.Components;
using Content.Shared._Sunrise.Shipyard.Components;
using Content.Shared.Database;

namespace Content.Server._Sunrise.Shipyard;

public sealed partial class ShipyardSystem
{
    // Административный повторный розыгрыш скидок без вмешательства в текущие покупки.

    /// <summary>
    /// Обновляет скидки общего пула консоли. Зарезервированные покупками предложения не изменяет.
    /// </summary>
    public bool TryRerollDiscounts(Entity<ShipyardConsoleComponent?> ent, out int offers, out string? reason)
    {
        offers = 0;
        if (!Resolve(ent, ref ent.Comp, false))
        {
            reason = "shipyard-console-unavailable";
            return false;
        }

        Entity<ShipyardConsoleComponent> console = (ent.Owner, ent.Comp);
        if (!CanRerollDiscounts(console, out var station, out reason))
            return false;

        offers = DoRerollDiscounts(console, station);
        return true;
    }

    private bool CanRerollDiscounts(Entity<ShipyardConsoleComponent> ent, out EntityUid station,
        [NotNullWhen(false)] out string? reason)
    {
        station = default;
        reason = null;
        if (_station.GetOwningStation(ent) is not { } owningStation)
            reason = "shipyard-console-station-not-found";
        else if (ent.Comp.DiscountCount <= 0 || !float.IsFinite(ent.Comp.DiscountChance) || ent.Comp.DiscountChance <= 0)
            reason = "cmd-shipyarddiscountreroll-disabled";
        else
        {
            station = owningStation;
            if (TryComp<ShipyardDiscountsComponent>(station, out var discounts) &&
                discounts.Pools.TryGetValue(GetDiscountPoolKey(ent.Comp), out var pool) &&
                pool.Values.Any(offer => offer.ReservedBy != null))
                reason = "shipyard-console-discount-reserved";
        }

        return reason == null;
    }

    private int DoRerollDiscounts(Entity<ShipyardConsoleComponent> ent, EntityUid station)
    {
        var discounts = EnsureComp<ShipyardDiscountsComponent>(station);
        var key = GetDiscountPoolKey(ent.Comp);
        discounts.Pools.Remove(key);
        EnsureDiscountPool(ent);
        UpdateDiscountPoolUis(station, key);
        var offers = discounts.Pools[key].Count;
        _adminLogger.Add(LogType.Action, LogImpact.Medium,
            $"Rerolled shipyard discounts for {ToPrettyString(ent):console} at {ToPrettyString(station):station}: {offers} offers.");
        return offers;
    }

    /// <summary>
    /// Обновляет каждый настроенный пул станции ровно один раз и считает пропущенные занятые пулы.
    /// </summary>
    public int RerollAllDiscounts(out int skipped)
    {
        var visited = new HashSet<(EntityUid, ShipyardDiscountPoolKey)>();
        var count = 0;
        skipped = 0;
        var query = EntityQueryEnumerator<ShipyardConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (console.DiscountCount <= 0 || !float.IsFinite(console.DiscountChance) || console.DiscountChance <= 0 ||
                _station.GetOwningStation(uid) is not { } station ||
                !visited.Add((station, GetDiscountPoolKey(console))))
                continue;

            if (TryRerollDiscounts((uid, console), out _, out _))
                count++;
            else
                skipped++;
        }

        return count;
    }
}
