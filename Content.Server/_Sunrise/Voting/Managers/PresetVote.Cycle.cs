// ReSharper disable once CheckNamespace
namespace Content.Server.Voting.Managers;

public sealed class PresetVoteCycle
{
    private readonly HashSet<string> _selectedPresetIds = new();

    public IReadOnlySet<string> SelectedPresetIds => _selectedPresetIds;
    /// <summary>
    /// Проверяет выбор ID пресета в цикле голосования.
    /// </summary>
    /// <param name="presetId"></param>
    /// <returns></returns>
    public bool IsSelected(string presetId) =>
        _selectedPresetIds.Contains(presetId);

    /// <summary>
    /// Проверяет доступные ID пресетов в цикле голосования.
    /// </summary>
    /// <param name="presetIds"></param>
    /// <returns></returns>
    public IEnumerable<string> GetAvailablePresetIds(IEnumerable<string> presetIds) =>
        System.Linq.Enumerable.Distinct(
            System.Linq.Enumerable.Where(presetIds, presetId => !IsSelected(presetId)));

    /// <summary>
    /// Помечает выбранным ID пресета в цикле голосования.
    /// </summary>
    /// <param name="presetId"></param>
    public void MarkSelected(string presetId) =>
        _selectedPresetIds.Add(presetId);

    /// <summary>
    /// Очищает текущий цикл голосования.
    /// </summary>
    public void Reset() =>
        _selectedPresetIds.Clear();
}
