using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Sunrise.Surveys.Commands;

[AdminCommand(AdminFlags.Server)]
public sealed partial class SurveyRefreshCommand : IConsoleCommand
{
    [Dependency] private IEntityManager _entities = default!;

    public string Command => "surveysrefresh";
    public string Description => "Запросить обновление каталога опросов.";
    public string Help => Command;

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        shell.WriteLine(_entities.System<SurveySystem>().RequestRefresh()
            ? "Обновление каталога запрошено."
            : "Опросы выключены или не настроены.");
    }
}

[AdminCommand(AdminFlags.Server)]
public sealed partial class SurveyStatusCommand : IConsoleCommand
{
    [Dependency] private IEntityManager _entities = default!;

    public string Command => "surveysstatus";
    public string Description => "Показать состояние каталога опросов.";
    public string Help => Command;

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        shell.WriteLine(_entities.System<SurveySystem>().GetStatus());
    }
}
