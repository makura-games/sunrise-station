using System.Linq;
using Content.Shared._Sunrise.Administration;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Administration.Commands;

/// <summary>
/// Разбор необязательных категорий нарушения в командах выдачи банов: один аргумент, категории через запятую.
/// </summary>
public static class BanViolationCategoryArgs
{
    private const char Separator = ',';

    /// <summary>
    /// Снимает категории с конца аргументов, если они переданы сверх ванильного набора.
    /// </summary>
    /// <returns><c>false</c>, если категории переданы, но хотя бы одна неизвестна или не выбирается вручную.</returns>
    public static bool TryExtract(
        IConsoleShell shell,
        ref string[] args,
        int vanillaMaxArgs,
        out string[] categories)
    {
        categories = [];
        if (args.Length != vanillaMaxArgs + 1)
            return true;

        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        var ids = Split(args[^1]);
        foreach (var id in ids)
        {
            // Невыбираемые категории, например automatic, ставит только сама игра.
            if (BanViolationCategories.TryGet(prototypes, id, out var category) && category.Selectable)
                continue;

            shell.WriteError(Loc.GetString("cmd-ban-invalid-violation-category", ("category", id)));
            return false;
        }

        if (ids.Length == 0)
        {
            shell.WriteError(Loc.GetString("cmd-ban-invalid-violation-category", ("category", args[^1])));
            return false;
        }

        categories = ids;
        args = args[..^1];
        return true;
    }

    /// <summary>
    /// Подсказка дополняет последнюю категорию в списке, не предлагая уже указанные.
    /// </summary>
    public static CompletionResult GetCompletion(string arg)
    {
        var separatorIndex = arg.LastIndexOf(Separator);
        var prefix = separatorIndex < 0 ? string.Empty : arg[..(separatorIndex + 1)];
        var chosen = Split(prefix);

        var options = BanViolationCategories.GetSelectable(IoCManager.Resolve<IPrototypeManager>())
            .Where(category => !chosen.Contains(category.ID))
            .Select(category => new CompletionOption(prefix + category.ID, Loc.GetString(category.Name)));

        return CompletionResult.FromHintOptions(options, Loc.GetString("cmd-ban-hint-violation-category"));
    }

    private static string[] Split(string arg)
    {
        return arg.Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct()
            .ToArray();
    }
}
