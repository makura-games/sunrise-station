using System.Linq;
using Content.Shared.Administration;
using Content.Shared.Ghost.Components;
using Robust.Shared.Console;

namespace Content.Server._Sunrise.CloudEmotes.Commands;

[AnyCommand]
public sealed partial class CloudEmoteCommand : LocalizedEntityCommands
{
    [Dependency] private CloudEmoteSystem _cloudEmote = default!;

    public override string Command => "emote";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(_cloudEmote.Emotes.Keys.ToArray(), Loc.GetString("cmd-emote-hint-1"))
            : CompletionResult.Empty;
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (shell.Player?.AttachedEntity is not { } entity)
        {
            shell.WriteError(Loc.GetString("shell-only-players-can-run-this-command"));
            return;
        }

        if (EntityManager.HasComponent<GhostComponent>(entity))
        {
            shell.WriteError(Loc.GetString("cmd-emote-ghost"));
            return;
        }

        if (!_cloudEmote.Emotes.TryGetValue(args[0], out var emote))
        {
            shell.WriteError(Loc.GetString("cmd-emote-invalid-emote"));
            return;
        }

        if (!_cloudEmote.TryStartEmote(entity, emote))
            shell.WriteError(Loc.GetString("cmd-emote-timeout"));
    }
}
