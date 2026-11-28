using System.Globalization;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.ClockworkCult.Commands;

/// <summary>
/// Админ-команда быстрого тестирования волны конвертации станции из текущей позиции игрока или призрака.
/// </summary>
[AdminCommand(AdminFlags.Debug)]
public sealed partial class ClockworkTestWaveCommand : LocalizedEntityCommands
{
    [Dependency] private WorldConversionSystem _worldConversion = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override string Command => "clockwork_test_wave";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length >= 1 && string.Equals(args[0], "stop", StringComparison.OrdinalIgnoreCase))
        {
            _worldConversion.ClearPendingConversions();
            shell.WriteLine(Loc.GetString("cmd-clockwork_test_wave-stopped"));
            return;
        }

        if (shell.Player?.AttachedEntity is not { } playerUid)
        {
            shell.WriteError(Loc.GetString("cmd-clockwork_test_wave-no-entity"));
            return;
        }

        var duration = 19.0f;
        if (args.Length >= 1)
        {
            if (!float.TryParse(args[0], CultureInfo.InvariantCulture, out var parsedDuration) ||
                !float.IsFinite(parsedDuration) || parsedDuration < 0.5f || parsedDuration > 60f)
            {
                shell.WriteError(Loc.GetString("cmd-clockwork_test_wave-invalid-duration", ("value", args[0])));
                return;
            }

            duration = Math.Clamp(parsedDuration, 0.5f, 60f);
        }

        var mapCoords = _transform.GetMapCoordinates(playerUid);
        if (mapCoords.MapId == MapId.Nullspace)
        {
            shell.WriteError(Loc.GetString("cmd-clockwork_test_wave-no-map"));
            return;
        }

        _worldConversion.StartStationConversionWave(
            mapCoords.MapId,
            mapCoords.Position,
            "ClockworkWorldConversion",
            targetDurationSeconds: duration,
            applyEntityEffects: true);

        shell.WriteLine(Loc.GetString(
            "cmd-clockwork_test_wave-started",
            ("map", mapCoords.MapId.ToString()),
            ("x", mapCoords.Position.X.ToString("0.0", CultureInfo.InvariantCulture)),
            ("y", mapCoords.Position.Y.ToString("0.0", CultureInfo.InvariantCulture)),
            ("duration", duration.ToString("0.0", CultureInfo.InvariantCulture))));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length == 1)
            return CompletionResult.FromHintOptions(new[] { "19", "12", "30", "stop" }, Loc.GetString("cmd-clockwork_test_wave-hint-duration"));

        return CompletionResult.Empty;
    }
}
