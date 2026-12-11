// ReSharper disable once CheckNamespace
namespace Content.Server.Voting.Managers;

public sealed class PresetVoteCycle
{
    private readonly HashSet<string> _selectedPresetIds = new();

    public IReadOnlySet<string> SelectedPresetIds => _selectedPresetIds;

    private bool IsSelected(string presetId)
    {
        return _selectedPresetIds.Contains(presetId);
    }

    public IEnumerable<string> GetAvailablePresetIds(IEnumerable<string> presetIds)
    {
        return System.Linq.Enumerable.Distinct(
            System.Linq.Enumerable.Where(presetIds, presetId => !IsSelected(presetId)));
    }

    public void MarkSelected(string presetId)
    {
        _selectedPresetIds.Add(presetId);
    }

    public void Reset()
    {
        _selectedPresetIds.Clear();
    }
}
