using System.Globalization;
using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared._Sunrise.WorldConversion;
using Robust.Shared.Console;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.WorldConversion.Commands;

/// <summary>Запускает выбранную волну из текущей позиции игрока или призрака.</summary>
[AdminCommand(AdminFlags.Debug)]
public sealed partial class TestConversionWaveCommand : LocalizedEntityCommands
{
    [Dependency] private WorldConversionSystem _worldConversion = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override string Command => "test_conversion_wave";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 1 && args[0] == "stop")
        {
            _worldConversion.ClearPendingConversions();
            shell.WriteLine(Loc.GetString("cmd-test_conversion_wave-stopped"));
            return;
        }

        if (args.Length == 1 && args[0] == "list")
        {
            foreach (var wave in _prototypes.EnumeratePrototypes<WorldConversionWavePrototype>().OrderBy(p => p.ID))
                shell.WriteLine($"{wave.ID}: {Loc.GetString(wave.Name)}");
            return;
        }

        if (args.Length is < 1 or > 3)
        {
            shell.WriteError(Help);
            return;
        }

        if (!_prototypes.TryIndex<WorldConversionWavePrototype>(args[0], out var prototype))
        {
            shell.WriteError(Loc.GetString("cmd-test_conversion_wave-unknown", ("id", args[0])));
            return;
        }

        float? duration = null;
        if (args.Length >= 2)
        {
            if (!float.TryParse(args[1], CultureInfo.InvariantCulture, out var value) ||
                !float.IsFinite(value) || value < 0.5f || value > 60)
            {
                shell.WriteError(Loc.GetString("cmd-test_conversion_wave-invalid-duration"));
                return;
            }
            duration = value;
        }

        float? radius = null;
        if (args.Length >= 3)
        {
            if (!float.TryParse(args[2], CultureInfo.InvariantCulture, out var value) ||
                !float.IsFinite(value) || value <= 0)
            {
                shell.WriteError(Loc.GetString("cmd-test_conversion_wave-invalid-radius"));
                return;
            }
            radius = value;
        }

        if (shell.Player?.AttachedEntity is not { } playerUid)
        {
            shell.WriteError(Loc.GetString("cmd-test_conversion_wave-no-entity"));
            return;
        }

        var center = _transform.GetMapCoordinates(playerUid);
        if (center.MapId == MapId.Nullspace)
        {
            shell.WriteError(Loc.GetString("cmd-test_conversion_wave-no-map"));
            return;
        }

        if (!_worldConversion.TryStartWaveFromPrototype(center, prototype.ID, playerUid, duration, radius))
        {
            shell.WriteError(Loc.GetString("cmd-test_conversion_wave-failed"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-test_conversion_wave-started",
            ("wave", Loc.GetString(prototype.Name)), ("map", center.MapId.ToString()),
            ("duration", duration ?? prototype.Settings.Duration),
            ("radius", (radius ?? prototype.Settings.Radius)?.ToString(CultureInfo.InvariantCulture)
                ?? Loc.GetString("cmd-test_conversion_wave-whole-map"))));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(
                _prototypes.EnumeratePrototypes<WorldConversionWavePrototype>()
                    .OrderBy(p => p.ID).Select(p => new CompletionOption(p.ID, Loc.GetString(p.Name)))
                    .Concat(new[] { new CompletionOption("list"), new CompletionOption("stop") }),
                Loc.GetString("cmd-test_conversion_wave-hint-wave")),
            2 => CompletionResult.FromHintOptions(new[] { "19", "12", "30" },
                Loc.GetString("cmd-test_conversion_wave-hint-duration")),
            3 => CompletionResult.FromHintOptions(new[] { "10", "30", "100" },
                Loc.GetString("cmd-test_conversion_wave-hint-radius")),
            _ => CompletionResult.Empty,
        };
    }
}
