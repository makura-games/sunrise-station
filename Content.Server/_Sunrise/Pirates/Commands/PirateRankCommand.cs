using System.Linq;
using Content.Server.Administration;
using Content.Server.Salvage.JobBoard;
using Content.Shared._Sunrise.Pirate;
using Content.Shared.Administration;
using JetBrains.Annotations;
using Robust.Shared.Console;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.Pirates.Commands;

[UsedImplicitly]
[AdminCommand(AdminFlags.Debug)]
public sealed partial class PirateRankCommand : IConsoleCommand
{
    [Dependency] private IEntityManager _entities = default!;

    public string Command => "piraterank";
    public string Description => Loc.GetString("pirate-rank-command-description");
    public string Help => Loc.GetString("pirate-rank-command-help");

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 1 or > 2)
        {
            shell.WriteError(Help);
            return;
        }

        EntityUid station;
        if (args.Length == 2)
        {
            if (!NetEntity.TryParse(args[1], out var netStation) ||
                !_entities.TryGetEntity(netStation, out var entity) || entity == null)
            {
                shell.WriteError(Loc.GetString("pirate-rank-command-invalid-station"));
                return;
            }
            station = entity.Value;
        }
        else
        {
            var stations = new List<EntityUid>();
            var query = _entities.AllEntityQueryEnumerator<PirateStationComponent, SalvageJobsDataComponent>();
            while (query.MoveNext(out var uid, out _, out _))
                stations.Add(uid);

            if (stations.Count == 0)
            {
                shell.WriteError(Loc.GetString("pirate-rank-command-no-station"));
                return;
            }

            if (stations.Count > 1)
            {
                shell.WriteError(Loc.GetString("pirate-rank-command-multiple-stations",
                    ("stations", string.Join(", ", stations.Select(uid => _entities.GetNetEntity(uid).ToString())))));
                return;
            }
            station = stations[0];
        }

        var jobs = _entities.System<SalvageJobBoardSystem>();
        if (!jobs.TryGetPirateDebugRankLimit(station, out var maxRank))
        {
            shell.WriteError(Loc.GetString("pirate-rank-command-invalid-station"));
            return;
        }

        int? rank;
        switch (args[0].ToLowerInvariant())
        {
            case "reset":
                rank = null;
                break;
            case "max":
                rank = maxRank;
                break;
            default:
                if (!int.TryParse(args[0], out var parsed) || parsed < 0 || parsed > maxRank)
                {
                    shell.WriteError(Loc.GetString("pirate-rank-command-invalid-rank", ("max", maxRank)));
                    return;
                }
                rank = parsed;
                break;
        }

        if (!jobs.TrySetPirateDebugRank(station, rank) ||
            !_entities.TryGetComponent<SalvageJobsDataComponent>(station, out var data))
        {
            shell.WriteError(Loc.GetString("pirate-rank-command-invalid-station"));
            return;
        }

        shell.WriteLine(Loc.GetString("pirate-rank-command-success",
            ("station", _entities.GetNetEntity(station).ToString()),
            ("rank", FormattedMessage.RemoveMarkupPermissive(Loc.GetString(jobs.GetRank((station, data)).Title)))));
    }
}
