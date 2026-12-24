using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Radio.EntitySystems;
using Content.Server.Station.Systems;
using Content.Server.Stack;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Labels.EntitySystems;
using Content.Shared.Paper;
using Content.Shared.Radio;
using Content.Shared.Stacks;
using Content.Shared.Salvage.JobBoard;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.Salvage.JobBoard;

public sealed partial class SalvageJobBoardSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private CargoSystem _cargo = default!;
    [Dependency] private LabelSystem _label = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    // Sunrise added - спавнит физическую награду за пиратские задания.
    [Dependency] private StackSystem _stack = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        SubscribeLocalEvent<EntitySoldEvent>(OnSold);
        SubscribeLocalEvent<SalvageJobBoardConsoleComponent, BoundUIOpenedEvent>(OnBUIOpened);
        Subs.BuiEvents<SalvageJobBoardConsoleComponent>(SalvageJobBoardUiKey.Key,
            subs =>
            {
                subs.Event<JobBoardPrintLabelMessage>(OnPrintLabelMessage);
            });
    }

    private void OnSold(ref EntitySoldEvent args)
    {
        if (!TryComp<SalvageJobsDataComponent>(args.Station, out var salvageJobsData))
            return;

        foreach (var sold in args.Sold)
        {
            if (!FulfillsSalvageJob(sold, (args.Station, salvageJobsData), out var jobId))
                continue;
            // Sunrise edit - выдаём дополнительную награду после успешного выполнения задания.
            if (TryCompleteSalvageJob((args.Station, salvageJobsData), jobId.Value))
            {
                var job = ProtoMan.Index(jobId.Value);
                var coordinates = Transform(sold).Coordinates;

                if (job.Tickets > 0)
                    _stack.SpawnMultipleAtPosition(new ProtoId<StackPrototype>("SalvageTicket"), job.Tickets, coordinates);

                var doubloons = job.Doubloons;
                if (doubloons > 0)
                    _stack.SpawnMultipleAtPosition(new ProtoId<StackPrototype>("Doubloon"), doubloons, coordinates);
            }
        }
    }

    /// <summary>
    /// Gets the jobs that the station can currently access.
    /// </summary>
    public List<ProtoId<CargoBountyPrototype>> GetAvailableJobs(Entity<SalvageJobsDataComponent> ent)
    {
        var outJobs = new List<ProtoId<CargoBountyPrototype>>();
        var availableGroups = new HashSet<ProtoId<CargoBountyGroupPrototype>>();

        // Sunrise edit start - отладочный ранг не изменяет историю выполненных заданий
        if (ent.Comp.DebugRankIndex == ent.Comp.RankThresholds.Count)
            return outJobs;
        var completedCount = ent.Comp.DebugRankIndex is { } debugRank
            ? ent.Comp.RankThresholds.Keys.ElementAt(debugRank)
            : ent.Comp.CompletedJobs.Count;
        // Sunrise edit end
        foreach (var (thresholds, rank) in ent.Comp.RankThresholds)
        {
            if (completedCount < thresholds)
                continue;
            if (rank.BountyGroup == null)
                continue;
            availableGroups.Add(rank.BountyGroup.Value);
        }

        foreach (var bounty in ProtoMan.EnumeratePrototypes<CargoBountyPrototype>())
        {
            if (ent.Comp.CompletedJobs.Contains(bounty))
                continue;

            if (availableGroups.Contains(bounty.Group))
                outJobs.Add(bounty);
        }

        return outJobs;
    }

    /// <summary>
    /// Gets the "progression" of a rank, expressed as on the range [0, 1]
    /// </summary>
    public float GetRankProgression(Entity<SalvageJobsDataComponent> ent)
    {
        if (ent.Comp.DebugRankIndex is { } debugRank) // Sunrise added - отображаем отладочный ранг
            return debugRank == ent.Comp.RankThresholds.Count ? 1f : 0f;

        // Need to have at least two of these.
        if (ent.Comp.RankThresholds.Count <= 1)
            return 1;
        var completedCount = ent.Comp.CompletedJobs.Count;

        for (var i = ent.Comp.RankThresholds.Count - 1; i >= 0; i--)
        {
            var low = ent.Comp.RankThresholds.Keys.ElementAt(i);

            if (completedCount < low)
                continue;

            // don't worry abooouuuuut it (it'll be O K !)
            var high = i != ent.Comp.RankThresholds.Count - 1
                ? ent.Comp.RankThresholds.Keys.ElementAt(i + 1)
                :  ProtoMan.EnumeratePrototypes<CargoBountyPrototype>()
                .Count(p => ent.Comp.RankThresholds.Values
                    .Select(r => r.BountyGroup)
                    .Contains(p.Group));

            return (completedCount - low) / (float)(high - low);
        }

        return 1f;
    }

    /// <summary>
    /// Checks if the current station is the max rank
    /// </summary>
    public bool IsMaxRank(Entity<SalvageJobsDataComponent> ent)
    {
        if (ent.Comp.DebugRankIndex is { } debugRank) // Sunrise added - учитываем отладочный ранг
            return debugRank == ent.Comp.RankThresholds.Count;
        return GetAvailableJobs(ent).Count == 0;
    }

    /// <summary>
    /// Gets the current rank of the station
    /// </summary>
    public SalvageRankDatum GetRank(Entity<SalvageJobsDataComponent> ent)
    {
        if (ent.Comp.DebugRankIndex is { } debugRank) // Sunrise added - отображаем выбранный отладочный ранг
            return debugRank == ent.Comp.RankThresholds.Count
                ? ent.Comp.MaxRank
                : ent.Comp.RankThresholds.Values.ElementAt(debugRank);
        if (IsMaxRank(ent))
            return ent.Comp.MaxRank;
        var completedCount = ent.Comp.CompletedJobs.Count;

        foreach (var (threshold, rank) in ent.Comp.RankThresholds.Reverse())
        {
            if (completedCount < threshold)
                continue;

            return rank;
        }
        // base case
        return ent.Comp.RankThresholds[0];
    }

    /// <summary>
    ///
    /// </summary>
    /// <param name="ent"></param>
    /// <param name="job"></param>
    /// <returns></returns>
    public bool TryCompleteSalvageJob(Entity<SalvageJobsDataComponent> ent, ProtoId<CargoBountyPrototype> job)
    {
        if (!GetAvailableJobs(ent).Contains(job))
            return false;

        var jobProto = ProtoMan.Index(job);

        var oldRank = GetRank(ent);

        ent.Comp.CompletedJobs.Add(job);

        var newRank = GetRank(ent);

        // Add reward
        if (TryComp<StationBankAccountComponent>(ent, out var stationBankAccount))
        {
            _cargo.UpdateBankAccount(
                (ent.Owner, stationBankAccount),
                jobProto.Reward,
                _cargo.CreateAccountDistribution((ent,  stationBankAccount)));
        }

        // We ranked up!
        if (oldRank != newRank)
        {
            // We need to find a computer to send the message from.
            var computerQuery = EntityQueryEnumerator<SalvageJobBoardConsoleComponent>();
            while (computerQuery.MoveNext(out var uid, out _))
            {
                if (_station.GetOwningStation(uid) != ent.Owner)
                    continue;

                var message = Loc.GetString(ent.Comp.RankUpAnnouncement,
                    ("rank", FormattedMessage.RemoveMarkupPermissive(Loc.GetString(newRank.Title))));
                _radio.SendRadioMessage(uid, message, ent.Comp.RankUpChannel, uid, false);
                break;
            }

            if (newRank.UnlockedMarket is { } market &&
                TryComp<StationCargoOrderDatabaseComponent>(ent, out var stationCargoOrder))
            {
                stationCargoOrder.Markets.Add(market);
            }
        }

        var enumerator = EntityQueryEnumerator<SalvageJobBoardConsoleComponent>();
        while (enumerator.MoveNext(out var consoleUid, out var console))
        {
            if (_station.GetOwningStation(consoleUid) != ent.Owner)
                continue;

            UpdateUi((consoleUid, console), ent);
        }

        return true;
    }

    /// <summary>
    /// Checks if a given entity fulfills a bounty for the station.
    /// </summary>
    public bool FulfillsSalvageJob(EntityUid uid, Entity<SalvageJobsDataComponent>? station, [NotNullWhen(true)] out ProtoId<CargoBountyPrototype>? job)
    {
        job = null;

        if (!_label.TryGetLabel<JobBoardLabelComponent>(uid, out var labelEnt))
            return false;

        if (labelEnt.Value.Comp.JobId is not { } jobId)
            return false;

        job = jobId;

        if (station is null)
        {
            if (_station.GetOwningStation(uid) is not { } stationUid ||
                !TryComp<SalvageJobsDataComponent>(stationUid, out var stationComp))
                return false;

            station = (stationUid, stationComp);
        }

        if (!GetAvailableJobs((station.Value, station.Value.Comp)).Contains(job.Value))
            return false;


        if (!_cargo.IsBountyComplete(uid, job))
            return false;

        return true;
    }

    private void OnBUIOpened(Entity<SalvageJobBoardConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is not SalvageJobBoardUiKey.Key)
            return;

        if (_station.GetOwningStation(ent.Owner) is not { } station ||
            !TryComp<SalvageJobsDataComponent>(station, out var jobData))
            return;

        UpdateUi(ent, (station, jobData));
    }

    private void OnPrintLabelMessage(Entity<SalvageJobBoardConsoleComponent> ent, ref JobBoardPrintLabelMessage args)
    {
        if (_timing.CurTime < ent.Comp.NextPrintTime)
            return;

        if (_station.GetOwningStation(ent) is not { } station ||
            !TryComp<SalvageJobsDataComponent>(station, out var jobsData))
            return;

        if (!ProtoMan.TryIndex<CargoBountyPrototype>(args.JobId, out var job))
            return;

        if (!GetAvailableJobs((station, jobsData)).Contains(args.JobId))
            return;

        _audio.PlayPvs(ent.Comp.PrintSound, ent);
        var label = SpawnAtPosition(ent.Comp.LabelEntity, Transform(ent).Coordinates);
        EnsureComp<JobBoardLabelComponent>(label).JobId = job.ID;

        var target = new List<string>();
        foreach (var entry in job.Entries)
        {
            target.Add(Loc.GetString("bounty-console-manifest-entry",
                ("amount", entry.Amount),
                ("item", Loc.GetString(entry.Name))));
        }
        var content = Loc.GetString("job-board-label-text", ("target", string.Join(',', target)), ("reward", job.Reward));
        // Sunrise added - показываем дополнительную награду на этикетке пиратского задания.
        if (job.Doubloons > 0)
            content += "\n" + Loc.GetString("pirate-job-board-doubloon-reward", ("amount", job.Doubloons));
        if (job.Tickets > 0)
            content += "\n" + Loc.GetString("salvage-job-board-tickets-reward", ("amount", job.Tickets));
        _paper.SetContent(label, content);

        ent.Comp.NextPrintTime = _timing.CurTime + ent.Comp.PrintDelay;
    }

    private void UpdateUi(Entity<SalvageJobBoardConsoleComponent> ent, Entity<SalvageJobsDataComponent> stationEnt)
    {
        var state = new SalvageJobBoardConsoleState(
            GetRank(stationEnt).Title,
            GetRankProgression(stationEnt),
            GetAvailableJobs(stationEnt));

        _ui.SetUiState(ent.Owner, SalvageJobBoardUiKey.Key, state);
    }
}
