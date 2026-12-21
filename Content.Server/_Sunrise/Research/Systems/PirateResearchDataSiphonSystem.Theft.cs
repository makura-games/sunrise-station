using Content.Server._Sunrise.Research.Components;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Research.Systems;
using Content.Server.Stack;
using Content.Server.Station.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.Research.Systems;

public sealed partial class PirateResearchDataSiphonSystem
{
    [Dependency] private CargoSystem _cargo = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ResearchSystem _research = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private StationSystem _station = default!;

    /// <summary>
    /// Runs one financial theft and optionally steals one technology.
    /// </summary>
    public bool TryRunCycle(
        Entity<PirateResearchDataSiphonComponent, ActivePirateResearchDataSiphonComponent> siphon)
    {
        if (!TryGetMainStationBank(out var station, out var bank))
            return false;

        var accounts = new List<ProtoId<CargoAccountPrototype>>(bank.Comp.Accounts.Keys);
        var bankReward = accounts.Count * siphon.Comp1.AccountTheftAmount;
        foreach (var account in accounts)
        {
            _cargo.UpdateBankAccount(bank.AsNullable(), -siphon.Comp1.AccountTheftAmount, account);
        }

        var technologyReward = 0;
        string? technologyName = null;
        if (TrySelectTechnologyForTheft(station, out var database, out var technology) &&
            _research.TryStealTechnology(database.AsNullable(), technology.ID))
        {
            technologyName = Loc.GetString(technology.Name);
            siphon.Comp1.PendingTechnologyReturns.Add(technology.ID);
            technologyReward = technology.Tier switch
            {
                <= 1 => siphon.Comp1.TierOneTechnologyReward,
                2 => siphon.Comp1.TierTwoTechnologyReward,
                _ => siphon.Comp1.TierThreeTechnologyReward,
            };
        }

        _stack.SpawnAtPosition(
            bankReward + technologyReward,
            siphon.Comp1.RewardStack,
            Transform(siphon).Coordinates);
        AnnounceExactPositionIfNeeded((siphon, siphon.Comp1), bankReward, technologyName);
        CreateCyclePing((siphon, siphon.Comp1));
        return true;
    }

    /// <summary>
    /// Selects one stealable technology from the station's most developed eligible research server.
    /// </summary>
    public bool TrySelectTechnologyForTheft(
        EntityUid station,
        out Entity<TechnologyDatabaseComponent> database,
        out TechnologyPrototype technology)
    {
        database = default;
        technology = default!;
        List<TechnologyPrototype>? candidates = null;
        var highestResearchCount = -1;

        var query = EntityQueryEnumerator<ResearchServerComponent, TechnologyDatabaseComponent>();
        while (query.MoveNext(out var uid, out _, out var currentDatabase))
        {
            if (HasComp<ResearchClientComponent>(uid) || _station.GetOwningStation(uid) != station)
                continue;

            var currentCandidates = _research.GetStealableTechnologies(currentDatabase);
            if (currentCandidates.Count == 0 ||
                currentDatabase.UnlockedTechnologies.Count <= highestResearchCount)
            {
                continue;
            }

            database = (uid, currentDatabase);
            candidates = currentCandidates;
            highestResearchCount = currentDatabase.UnlockedTechnologies.Count;
        }

        if (candidates == null)
            return false;

        technology = _random.Pick(candidates);
        return true;
    }

    private bool TryGetMainStationBank(
        out EntityUid station,
        out Entity<StationBankAccountComponent> bank)
    {
        var query = EntityQueryEnumerator<MainStationComponent, StationBankAccountComponent>();
        if (query.MoveNext(out station, out _, out var bankComponent))
        {
            bank = (station, bankComponent);
            return true;
        }

        station = default;
        bank = default;
        return false;
    }
}
