using Content.Server.Administration;
using Content.Shared._Sunrise.Scenarios;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Scenarios;

/// <summary>
/// Выбирает сценарий на один или несколько следующих раундов.
/// </summary>
[AdminCommand(AdminFlags.Round)]
public sealed partial class SetScenarioCommand : LocalizedEntityCommands
{
    [Dependency] private ScenarioSystem _scenario = default!;

    public override string Command => "setscenario";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 1 or > 2)
        {
            shell.WriteError(Loc.GetString("shell-need-between-arguments",
                ("lower", 1),
                ("upper", 2),
                ("currentAmount", args.Length)));
            return;
        }

        var rounds = 1;
        if (args.Length == 2 && (!int.TryParse(args[1], out rounds) || rounds < 1))
        {
            shell.WriteError(Loc.GetString("cmd-setscenario-invalid-rounds"));
            return;
        }

        ProtoId<ScenarioPrototype> scenario = args[0];
        if (!_scenario.TrySelect(scenario, rounds, out var reason))
        {
            shell.WriteError(reason);
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-setscenario-success",
            ("scenario", _scenario.GetName(scenario)),
            ("rounds", rounds)));

        WriteLimits(shell, scenario);
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(
                CompletionHelper.PrototypeIDs<ScenarioPrototype>(),
                Loc.GetString("cmd-setscenario-hint-id")),
            2 => CompletionResult.FromHint(Loc.GetString("cmd-setscenario-hint-rounds")),
            _ => CompletionResult.Empty,
        };
    }

    /// <summary>
    /// Предупреждает, если выбор подействует не сразу или его отменяет карта.
    /// </summary>
    private void WriteLimits(IConsoleShell shell, ProtoId<ScenarioPrototype> scenario)
    {
        if (_scenario.Active != null)
        {
            shell.WriteLine(Loc.GetString("cmd-setscenario-next-round"));
            return;
        }

        var roundScenario = _scenario.GetRoundScenario();
        if (roundScenario != scenario)
        {
            shell.WriteLine(Loc.GetString("cmd-setscenario-forced-map",
                ("scenario", _scenario.GetName(roundScenario))));
        }
    }
}
