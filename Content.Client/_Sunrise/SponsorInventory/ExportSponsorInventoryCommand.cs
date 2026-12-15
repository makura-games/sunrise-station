using Content.Sunrise.Interfaces.Shared;
using Robust.Client.UserInterface;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;

namespace Content.Client._Sunrise.SponsorInventory;

/// <summary>
/// Выгружает изображения и тексты предметов каталога, полученного от сервера, для загрузки на сайт.
/// Формат выгрузки описан в <see cref="SponsorInventoryExporter"/>.
/// </summary>
public sealed class ExportSponsorInventoryCommand : LocalizedCommands
{
    private SponsorInventoryExporter? _exporter;

    public override string Command => "exportsponsorinventory";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length > 1)
        {
            shell.WriteError(Help);
            return;
        }

        var entityManager = IoCManager.Resolve<IEntityManager>();
        if (!entityManager.TrySystem<SunriseInventorySystem>(out var inventory) || !inventory.HasInventoryData)
        {
            shell.WriteError(Loc.GetString("cmd-exportsponsorinventory-no-data"));
            return;
        }

        if (_exporter is { Running: true })
        {
            shell.WriteError(Loc.GetString("cmd-exportsponsorinventory-busy"));
            return;
        }

        _exporter ??= new SponsorInventoryExporter();
        if (_exporter.Parent == null)
            IoCManager.Resolve<IUserInterfaceManager>().RootControl.AddChild(_exporter);

        var items = inventory.ReceivedItems;
        _exporter.Start(
            args.Length > 0 ? args[0] : GetProjectName(),
            inventory.Catalog.Version,
            items,
            result => OnFinished(shell, result));
        shell.WriteLine(Loc.GetString("cmd-exportsponsorinventory-started", ("count", items.Count)));
    }

    private static string GetProjectName()
    {
        ISharedSponsorsManager? sponsors;
        IoCManager.Instance!.TryResolveType(out sponsors);
        return sponsors?.GetSponsorProjectName() ?? string.Empty;
    }

    private void OnFinished(IConsoleShell shell, SponsorInventoryExportResult result)
    {
        if (result.Failed)
        {
            shell.WriteError(Loc.GetString("cmd-exportsponsorinventory-failed"));
            return;
        }

        shell.WriteLine(Loc.GetString(
            "cmd-exportsponsorinventory-done",
            ("items", result.Items),
            ("images", result.Images),
            ("path", result.Directory.ToString())));

        // Настоящий путь к пользовательским данным контенту неизвестен, поэтому папка открывается в проводнике.
        IoCManager.Resolve<IResourceManager>().UserData.OpenOsWindow(result.Directory);
    }
}
