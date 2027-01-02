using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Sunrise.Surveys.Commands;

[AdminCommand(AdminFlags.Server)]
public sealed partial class SurveyRefreshCommand : LocalizedEntityCommands
{
    [Dependency] private SurveySystem _surveys = default!;

    public override string Command => "surveysrefresh";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        shell.WriteLine(_surveys.RequestRefresh()
            ? Loc.GetString("cmd-surveysrefresh-requested")
            : Loc.GetString("cmd-surveysrefresh-inactive"));
    }
}

[AdminCommand(AdminFlags.Server)]
public sealed partial class SurveyStatusCommand : LocalizedEntityCommands
{
    [Dependency] private SurveySystem _surveys = default!;

    public override string Command => "surveysstatus";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        shell.WriteLine(_surveys.GetStatus());
    }
}
