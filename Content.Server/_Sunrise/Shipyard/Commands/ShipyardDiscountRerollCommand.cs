using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared._Sunrise.Shipyard.Components;
using Robust.Shared.Console;

namespace Content.Server._Sunrise.Shipyard.Commands;

/// <summary>
/// Повторно разыгрывает общие скидки всех верфей или верфи указанной консоли.
/// </summary>
[AdminCommand(AdminFlags.Debug)]
public sealed partial class ShipyardDiscountRerollCommand : LocalizedCommands
{
    [Dependency] private IEntityManager _entities = default!;

    public override string Command => "shipyarddiscountreroll";

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length != 1)
            return CompletionResult.Empty;

        var options = new List<CompletionOption>
        {
            new("all", Loc.GetString("cmd-shipyarddiscountreroll-hint-all")),
        };
        options.AddRange(CompletionHelper.Components<ShipyardConsoleComponent>(args[0], _entities));
        return CompletionResult.FromHintOptions(options, Loc.GetString("cmd-shipyarddiscountreroll-hint"));
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length > 1)
        {
            shell.WriteError(Help);
            return;
        }

        var shipyard = _entities.System<ShipyardSystem>();
        if (args.Length == 0 || args[0].Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            var count = shipyard.RerollAllDiscounts(out var skipped);
            shell.WriteLine(Loc.GetString("cmd-shipyarddiscountreroll-all", ("count", count), ("skipped", skipped)));
            return;
        }

        if (!_entities.TryParseNetEntity(args[0], out var uid) || !_entities.EntityExists(uid))
        {
            shell.WriteError(Loc.GetString("cmd-shipyarddiscountreroll-invalid-entity"));
            return;
        }

        if (!shipyard.TryRerollDiscounts((uid.Value, null), out var offers, out var reason))
        {
            shell.WriteError(Loc.GetString(reason!));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-shipyarddiscountreroll-success", ("count", offers)));
    }
}
