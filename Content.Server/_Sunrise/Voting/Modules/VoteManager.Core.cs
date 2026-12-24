// ReSharper disable once CheckNamespace

using System.Linq;

namespace Content.Server.Voting.Managers;

public sealed partial class VoteManager
{
    private List<Dictionary<string, bool>> _loadedModules = new();

    public static void Init()
    {
    }

    public void Load(string key, bool value)
    {
        Dictionary<string, bool> input = new();
        foreach (var module in _loadedModules.ToList())
        {
            if (!module.ContainsKey(key))
                _loadedModules.Add(module);
        }
    }
}
