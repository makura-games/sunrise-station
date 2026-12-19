using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Sunrise.ClockworkCult.Commands;

/// <summary>
/// Админ-команда быстрого тестирования Сердца Ратвара, Ковчега Правосудия и фазы апокалипсиса.
/// </summary>
[AdminCommand(AdminFlags.Debug)]
public sealed partial class ClockworkTestArkCommand : LocalizedEntityCommands
{
    [Dependency] private HeartOfRatvarSystem _heartSystem = default!;

    public override string Command => "clockwork_test_ark";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player?.AttachedEntity is not { } playerUid)
        {
            shell.WriteError(Loc.GetString("cmd-clockwork_test_ark-no-entity"));
            return;
        }

        float? countdownSeconds = null;
        if (args.Length >= 1)
        {
            if (!float.TryParse(args[0], System.Globalization.CultureInfo.InvariantCulture, out var parsedCountdown) ||
                !HeartOfRatvarSystem.IsValidTestDuration(parsedCountdown))
            {
                shell.WriteError(Loc.GetString("cmd-clockwork_test_ark-invalid-countdown", ("value", args[0])));
                return;
            }
            countdownSeconds = parsedCountdown;
        }

        float? apocalypseScale = null;
        if (args.Length >= 2)
        {
            if (!float.TryParse(args[1], System.Globalization.CultureInfo.InvariantCulture, out var parsedScale) ||
                !HeartOfRatvarSystem.IsValidTestDuration(parsedScale))
            {
                shell.WriteError(Loc.GetString("cmd-clockwork_test_ark-invalid-scale", ("value", args[1])));
                return;
            }
            apocalypseScale = parsedScale;
        }

        if (!_heartSystem.TryRunTestArkSetup(playerUid, countdownSeconds, apocalypseScale, out var report, out var error))
        {
            shell.WriteError(error);
            return;
        }

        shell.WriteLine(report);
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHint(Loc.GetString("cmd-clockwork_test_ark-hint-countdown")),
            2 => CompletionResult.FromHint(Loc.GetString("cmd-clockwork_test_ark-hint-scale")),
            _ => CompletionResult.Empty,
        };
    }
}
