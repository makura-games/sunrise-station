using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.Weather.Commands;

/// <summary>
/// Запускает следующую погоду из расписания карты, не дожидаясь конца затишья.
/// </summary>
[AdminCommand(AdminFlags.Fun)]
public sealed partial class WeatherStartCommand : LocalizedEntityCommands
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private WeatherScheduleSystem _schedule = default!;

    public override string Command => "weatherstart";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("cmd-weather-error-no-arguments"));
            return;
        }

        if (!int.TryParse(args[0], out var mapId) || !_map.TryGetMap(new MapId(mapId), out var map))
        {
            shell.WriteError(Loc.GetString("cmd-weather-error-wrong-map", ("id", args[0])));
            return;
        }

        if (!_schedule.TryStart(map.Value))
            shell.WriteError(Loc.GetString("sunrise-weather-start-error"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(
                CompletionHelper.MapIds(EntityManager),
                Loc.GetString("cmd-weather-hint-map-id"))
            : CompletionResult.Empty;
    }
}
