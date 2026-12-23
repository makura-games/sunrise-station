using System.Globalization;
using Content.Server.Administration;
using Content.Shared._Sunrise.Parallax;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Parallax.Commands;

/// <summary>
/// Запускает эффект неба на указанной карте. Нужна для ивентов и проверки визуала.
/// </summary>
[AdminCommand(AdminFlags.Fun)]
public sealed partial class SkyEffectAddCommand : LocalizedEntityCommands
{
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SkyEffectSystem _skyEffect = default!;

    public override string Command => "skyeffectadd";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 2 or > 3)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (!int.TryParse(args[0], out var mapIdValue) || !_map.TryGetMap(new MapId(mapIdValue), out var map))
        {
            shell.WriteError(Loc.GetString("cmd-parse-failure-mapid", ("arg", args[0])));
            return;
        }

        if (!_prototype.HasIndex<SkyEffectPrototype>(args[1]))
        {
            shell.WriteError(Loc.GetString("cmd-skyeffectadd-unknown-effect", ("effect", args[1])));
            return;
        }

        TimeSpan? duration = null;
        if (args.Length == 3)
        {
            if (!float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) ||
                !float.IsFinite(seconds) || seconds < 0f || seconds >= TimeSpan.MaxValue.TotalSeconds)
            {
                shell.WriteError(Loc.GetString("cmd-skyeffectadd-invalid-duration", ("duration", args[2])));
                return;
            }

            duration = TimeSpan.FromSeconds(seconds);
        }

        var id = _skyEffect.StartEffect(map.Value, args[1], duration);
        shell.WriteLine(Loc.GetString("cmd-skyeffectadd-started", ("effect", args[1]), ("mapId", mapIdValue), ("id", id)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(CompletionHelper.MapIds(EntityManager), Loc.GetString("cmd-skyeffectadd-hint-map")),
            2 => CompletionResult.FromHintOptions(CompletionHelper.PrototypeIDs<SkyEffectPrototype>(proto: _prototype), Loc.GetString("cmd-skyeffectadd-hint-effect")),
            3 => CompletionResult.FromHint(Loc.GetString("cmd-skyeffectadd-hint-duration")),
            _ => CompletionResult.Empty,
        };
    }
}
