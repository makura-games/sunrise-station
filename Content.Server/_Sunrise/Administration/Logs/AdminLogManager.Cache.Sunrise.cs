// ReSharper disable once CheckNamespace
namespace Content.Server.Administration.Logs;

public sealed partial class AdminLogManager
{
    private readonly object _cacheLock = new();
}
