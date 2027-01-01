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
    var folder = Path.Combine(root, project);
    var files = EnumerateFolder(folder, pattern);
    var privateFolder = Path.Combine(root, "SunrisePrivate", project);
    if (!Directory.Exists(privateFolder))
        return files;

    // Проект подключает приватные исходники и убирает файлы, которые они заменяют.
    var replaced = Patterns.CompileRemove().Matches(File.ReadAllText(Path.Combine(folder, $"{project}.csproj")))
        .Where(match => !match.Groups["required"].Success || File.Exists(GetProjectPath(folder, match, "required")))
        .Select(match => GetProjectPath(folder, match, "path"))
        .ToHashSet();
    return files.Where(file => !replaced.Contains(file)).Concat(EnumerateFolder(privateFolder, pattern));
}

static string GetProjectPath(string folder, Match match, string group)
{
    return Path.Combine(folder, match.Groups[group].Value.Replace('\\', Path.DirectorySeparatorChar));
}

static IEnumerable<string> EnumerateFolder(string folder, string pattern)
{
    return Directory.EnumerateDirectories(folder)
        .Where(directory => Path.GetFileName(directory) is not ("bin" or "obj"))
        .SelectMany(directory => Directory.EnumerateFiles(directory, pattern, SearchOption.AllDirectories))
        .Concat(Directory.EnumerateFiles(folder, pattern));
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

            text = RemoveComments(text);
            foreach (var match in Patterns.Call().Matches(text).Concat(Patterns.Attribute().Matches(text)))
            {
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

// Переводы строк остаются, чтобы не сбить номера.
static string RemoveComments(string code)
{
    return Patterns.CommentOrString().Replace(code, match => match.Value.StartsWith('/')
        ? " " + new string('\n', match.Value.AsSpan().Count('\n'))
        : match.Value);
}

// Один и тот же тип в разных файлах пишут с пространством имён и без него, в том числе внутри <>.
static string ShortName(Match match, string group) => Patterns.Qualifier().Replace(match.Groups[group].Value, "");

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
    // Внутри атрибута бывают скобки: [SubscribeLocalEvent(before: [typeof(FooSystem)])].
    private const string AttributeEnd = @"\b(?:[^\[\]]|\[[^\[\]]*\])*\]";
    // Обобщённые события бывают вложенными: InventoryRelayedEvent<GetVerbsEvent<Verb>>.
    private const string EventType = @"(?<event>[\w.]+(?:<(?>[^<>;]+|(?<open><)|(?<-open>>))*(?(open)(?!))>)?)";

    [GeneratedRegex(@"(?<![\w.])(?:this\.|base\.)?SubscribeLocalEvent\s*<\s*(?<comp>[\w.]+)\s*,\s*" + EventType + @"\s*>\s*\(")]
    public static partial Regex Call();

    [GeneratedRegex(@"\[SubscribeLocalEvent" + AttributeEnd + @"\s*(?:\[\w+" + AttributeEnd + @"\s*)*(?:\w+\s+)*void\s+\w+\s*\(\s*(?:Entity<\s*(?<comp>[\w.]+)\s*>\s*\w+|EntityUid\s+\w+\s*,\s*(?<comp>[\w.]+)\s+\w+)\s*,\s*(?:ref\s+|in\s+)?" + EventType + @"\s+\w+")]
    public static partial Regex Attribute();

    [GeneratedRegex(@"(?:\w+\.)+|\s+")]
    public static partial Regex Qualifier();

    // Строки ищем вместе с комментариями: // внутри строки комментарием не является.
    [GeneratedRegex(@"//[^\n]*|/\*[\s\S]*?\*/|@""(?:[^""]|"""")*""|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])+'")]
    public static partial Regex CommentOrString();

    [GeneratedRegex("<Compile Remove=\"(?<path>[^\"]+)\"(?: Condition=\"Exists\\('(?<required>[^']+)'\\)\")?")]
    public static partial Regex CompileRemove();
}
