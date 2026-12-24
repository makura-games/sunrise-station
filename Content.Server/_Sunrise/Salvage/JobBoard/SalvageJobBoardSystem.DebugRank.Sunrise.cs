using System.Linq;
using Content.Server.Cargo.Components;
using Content.Shared._Sunrise.Pirate;
using Content.Shared.Salvage.JobBoard;

namespace Content.Server.Salvage.JobBoard;

public sealed partial class SalvageJobBoardSystem
{
    public bool TryGetPirateDebugRankLimit(EntityUid station, out int maximumRank)
    {
        maximumRank = 0;
        if (!HasComp<PirateStationComponent>(station) ||
            !TryComp<SalvageJobsDataComponent>(station, out var jobs) ||
            !HasComp<StationCargoOrderDatabaseComponent>(station) ||
            jobs.RankThresholds.Count == 0)
            return false;

        maximumRank = jobs.RankThresholds.Count;
        return true;
    }

    /// <summary>
    /// Временно меняет ранг пиратов, сохраняя выполненные заказы и исходный доступ к рынкам.
    /// Передача null восстанавливает настоящий ранг.
    /// </summary>
    public bool TrySetPirateDebugRank(EntityUid station, int? rankIndex)
    {
        if (!HasComp<PirateStationComponent>(station) ||
            !TryComp<SalvageJobsDataComponent>(station, out var jobs) ||
            !TryComp<StationCargoOrderDatabaseComponent>(station, out var cargo) ||
            jobs.RankThresholds.Count == 0 ||
            rankIndex is < 0 || rankIndex > jobs.RankThresholds.Count)
            return false;

        if (rankIndex == null && jobs.DebugRankIndex == null)
            return true;

        var rankMarkets = jobs.RankThresholds.Values
            .Select(rank => rank.UnlockedMarket)
            .Append(jobs.MaxRank.UnlockedMarket)
            .Where(market => market != null)
            .Select(market => market!.Value)
            .ToHashSet();

        if (rankIndex != null && jobs.DebugRankIndex == null)
            jobs.DebugOriginalRankMarkets = cargo.Markets.Where(rankMarkets.Contains).ToHashSet();

        cargo.Markets.RemoveAll(rankMarkets.Contains);
        jobs.DebugRankIndex = rankIndex;

        var completedCount = jobs.CompletedJobs.Count;
        var currentIndex = 0;
        foreach (var (threshold, rank) in jobs.RankThresholds)
        {
            if ((rankIndex == null ? completedCount >= threshold : currentIndex <= rankIndex) &&
                rank.UnlockedMarket is { } market && !cargo.Markets.Contains(market))
                cargo.Markets.Add(market);
            currentIndex++;
        }

        if ((rankIndex == jobs.RankThresholds.Count ||
             rankIndex == null && IsMaxRank((station, jobs))) &&
            jobs.MaxRank.UnlockedMarket is { } maxMarket && !cargo.Markets.Contains(maxMarket))
            cargo.Markets.Add(maxMarket);

        if (rankIndex == null && jobs.DebugOriginalRankMarkets is { } originalMarkets)
        {
            foreach (var market in originalMarkets)
            {
                if (!cargo.Markets.Contains(market))
                    cargo.Markets.Add(market);
            }
            jobs.DebugOriginalRankMarkets = null;
        }

        _cargo.RefreshRankMarkets(station);
        var consoles = EntityQueryEnumerator<SalvageJobBoardConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            if (_station.GetOwningStation(uid) == station)
                UpdateUi((uid, console), (station, jobs));
        }

        return true;
    }
}
