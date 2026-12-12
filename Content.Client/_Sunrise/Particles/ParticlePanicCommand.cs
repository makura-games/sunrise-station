using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Немедленно уничтожает все эмиттеры и частицы: аварийный выход при сломанном или слишком тяжёлом эффекте.
/// </summary>
[AnyCommand]
public sealed partial class ParticlePanicCommand : LocalizedEntityCommands
{
    [Dependency] private ParticleSystem _particles = default!;

    public override string Command => "particlepanic";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        shell.WriteLine(Loc.GetString("cmd-particlepanic-cleared", ("count", _particles.KillAll())));
    }
}
