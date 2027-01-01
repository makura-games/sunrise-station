using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Sunrise.Silicons;

[AnyCommand]
internal sealed partial class StationAiTrackBorgCommand : LocalizedEntityCommands
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private StationAiNavigationSystem _navigation = default!;

    public override string Command => "sunrise_ai_track";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player?.AttachedEntity is not { } brain || args.Length != 1 ||
            !NetEntity.TryParse(args[0], out var net) || !_entities.TryGetEntity(net, out var borg))
            return;

        _navigation.TryTrack((brain, null), borg.Value);
    }
}
