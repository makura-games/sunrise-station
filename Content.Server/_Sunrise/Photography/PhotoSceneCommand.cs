using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Sunrise.Photography;

/// <summary>
/// Снимает мир от лица персонажа без устройства. Координаты выбирает обычная серверная камера.
/// </summary>
[AdminCommand(AdminFlags.Debug)]
internal sealed partial class PhotoSceneCommand : LocalizedEntityCommands
{
    [Dependency] private PhotoCaptureSystem _capture = default!;

    public override string Command => "photoscene";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } session || args is not ([] or ["capture"] or ["replay"]))
        {
            shell.WriteError(Help);
            return;
        }

        var replay = args is ["replay"];
        if (!_capture.TryDebugScene(session, replay))
            shell.WriteError(Loc.GetString(replay ? "photo-snapshot-unavailable" : "photo-scene-capture-failed"));
    }
}
