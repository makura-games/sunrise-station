using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.Parallax.Commands;

/// <summary>
/// Переводит все эффекты неба на указанной карте в фазу угасания.
/// </summary>
[AdminCommand(AdminFlags.Fun)]
public sealed partial class SkyEffectClearCommand : LocalizedEntityCommands
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SkyEffectSystem _skyEffect = default!;

    public override string Command => "skyeffectclear";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (!int.TryParse(args[0], out var mapIdValue) || !_map.TryGetMap(new MapId(mapIdValue), out var map))
        {
            shell.WriteError(Loc.GetString("cmd-parse-failure-mapid", ("arg", args[0])));
            return;
        }

        _skyEffect.StopAllEffects(map.Value);
        shell.WriteLine(Loc.GetString("cmd-skyeffectclear-cleared", ("mapId", mapIdValue)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.MapIds(EntityManager), Loc.GetString("cmd-skyeffectadd-hint-map"))
            : CompletionResult.Empty;
    }
}
