// Находит то, что компилируется, но роняет игру при запуске: дубли подписок и код, запрещённый песочницей.
// Запуск: dotnet run Tools/_sunrise/check_startup.cs
#:property PublishAot=false
#:property Nullable=enable

using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.RegularExpressions;

Console.OutputEncoding = Encoding.UTF8;

var root = Path.GetFullPath(Path.Combine(GetScriptDirectory(), "..", ".."));
var isDuplicated = HasDuplicateSubscriptions(root);
var isRejected = IsRejectedBySandbox(root);
return isDuplicated || isRejected ? 1 : 0;

static string GetScriptDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

static IEnumerable<string> EnumerateSources(string root, string project, string pattern = "*.cs")
{
    return Directory.EnumerateDirectories(Path.Combine(root, project))
        .Where(directory => Path.GetFileName(directory) is not ("bin" or "obj"))
        .SelectMany(directory => Directory.EnumerateFiles(directory, pattern, SearchOption.AllDirectories));
}

static bool HasDuplicateSubscriptions(string root)
{
    var subscriptions = new ConcurrentBag<Subscription>();
    foreach (var side in new[] { "Shared", "Server", "Client" })
    {
        Parallel.ForEach(EnumerateSources(root, $"Content.{side}"), file =>
        {
            var text = File.ReadAllText(file);
            if (!text.Contains("SubscribeLocalEvent"))
                return;

            foreach (var match in Patterns.Call().Matches(text).Concat(Patterns.Attribute().Matches(text)))
            {
                var lineStart = text.LastIndexOf('\n', match.Index) + 1;
                if (text.AsSpan(lineStart, match.Index - lineStart).TrimStart().StartsWith("//"))
                    continue;

                var line = text.AsSpan(0, match.Index).Count('\n') + 1;
                var place = $"{Path.GetRelativePath(root, file).Replace('\\', '/')}:{line}";
                subscriptions.Add(new Subscription(ShortName(match, "comp"), ShortName(match, "event"), side, place));
            }
        });
    }

    // Клиент и сервер работают в разных процессах, Shared есть в обоих.
    var duplicates = subscriptions
        .GroupBy(subscription => (subscription.Component, subscription.Event))
        .Where(group => new[] { "Server", "Client" }.Any(side => group.Count(item => item.Side == side || item.Side == "Shared") > 1))
        .OrderBy(group => group.Key)
        .ToList();

    foreach (var group in duplicates)
    {
        Console.WriteLine($"Дубль подписки <{group.Key.Component}, {group.Key.Event}>: {string.Join(", ", group.Select(item => item.Place).Order())}");
    }

    Console.WriteLine($"Подписок: {subscriptions.Count}, дублей: {duplicates.Count}");
    return duplicates.Count > 0;
}

static string ShortName(Match match, string group) => match.Groups[group].Value.Split('.')[^1];

static bool IsRejectedBySandbox(string root)
{
    var bin = Path.Combine(root, "bin", "Content.Client");
    string[] projects = ["Content.Shared", "Content.Client"];

    foreach (var project in projects)
    {
        var assembly = Path.Combine(bin, $"{project}.dll");
        var built = File.GetLastWriteTimeUtc(assembly);
        var changed = EnumerateSources(root, project)
            .Concat(EnumerateSources(root, project, "*.xaml"))
            .FirstOrDefault(file => File.GetLastWriteTimeUtc(file) > built);
        if (changed == null)
            continue;

        Console.WriteLine($"Песочница не проверена: {project}.dll старше {Path.GetRelativePath(root, changed)}.");
        Console.WriteLine("Соберите клиент и повторите: dotnet build Content.Client/Content.Client.csproj");
        return true;
    }

    AssemblyLoadContext.Default.Resolving += (context, name) =>
    {
        var path = Path.Combine(bin, $"{name.Name}.dll");
        return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
    };

    // Проверяем тем же кодом, что и клиент при запуске. В движке он internal, поэтому рефлексия.
    var engine = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(bin, "Robust.Shared.dll"));
    var log = Activator.CreateInstance(engine.GetType("Robust.Shared.Log.LogManager", true)!)!;
    var sawmill = engine.GetType("Robust.Shared.Log.ILogManager", true)!.GetProperty("RootSawmill")!.GetValue(log)!;
    var handler = Activator.CreateInstance(engine.GetType("Robust.Shared.Log.ConsoleLogHandler", true)!)!;
    var sawmillType = engine.GetType("Robust.Shared.Log.ISawmill", true)!;
    var warning = Enum.Parse(engine.GetType("Robust.Shared.Log.LogLevel", true)!, "Warning");
    sawmillType.GetProperty("Level")!.SetValue(sawmill, warning);
    sawmillType.GetMethod("AddHandler")!.Invoke(sawmill, [handler]);

    var checkerType = engine.GetType("Robust.Shared.ContentPack.AssemblyTypeChecker", true)!;
    var checker = Activator.CreateInstance(checkerType, sawmill);
    var check = checkerType.GetMethod("CheckAssembly", [typeof(Stream)])!;

    foreach (var project in projects)
    {
        using var stream = File.OpenRead(Path.Combine(bin, $"{project}.dll"));
        if ((bool)check.Invoke(checker, [stream])!)
            continue;

        Console.WriteLine($"Песочница отклонила {project}: клиент с этим кодом не запустится.");
        return true;
    }

    Console.WriteLine("Песочница: замечаний нет");
    return false;
}

internal sealed record Subscription(string Component, string Event, string Side, string Place);

internal static partial class Patterns
{
    [GeneratedRegex(@"(?<![\w.])(?:this\.|base\.)?SubscribeLocalEvent<\s*(?<comp>[\w.]+)\s*,\s*(?<event>[\w.]+(?:<[^<>]*>)?)\s*>\s*\(")]
    public static partial Regex Call();

    [GeneratedRegex(@"\[SubscribeLocalEvent\b[^\n]*\]\s*(?:\[[^\n]*\]\s*)*(?:\w+\s+)*void\s+\w+\s*\(\s*(?:Entity<\s*(?<comp>[\w.]+)\s*>\s*\w+|EntityUid\s+\w+\s*,\s*(?<comp>[\w.]+)\s+\w+)\s*,\s*(?:ref\s+|in\s+)?(?<event>[\w.]+(?:<[^<>]*>)?)\s+\w+")]
    public static partial Regex Attribute();
}
