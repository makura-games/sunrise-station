using Content.Shared._Sunrise.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Client._Sunrise.Audio;

/// <summary>
/// Правила выбора категории и независимые от сервера линейные множители громкости.
/// </summary>
internal sealed class SoundCategoryMixer
{
    private readonly Dictionary<string, SoundCategory> _files = new(StringComparer.Ordinal);
    private readonly List<(string Prefix, SoundCategory Category)> _paths = new();
    private readonly Dictionary<SoundCategory, float> _gains = new();

    public bool Active => _gains.Count != 0;

    public void ClearRules()
    {
        _files.Clear();
        _paths.Clear();
    }

    public void AddFile(string file, SoundCategory category)
    {
        // Один файл может повторяться в нескольких коллекциях одной категории.
        if (!_files.TryAdd(file, category) && _files[file] != category)
            throw new InvalidOperationException($"Conflicting sound categories for {file}: {_files[file]} and {category}");
    }

    public void AddPath(string prefix, SoundCategory category)
    {
        _paths.Add((prefix, category));
    }

    public void SortPaths()
    {
        _paths.Sort(static (a, b) => b.Prefix.Length.CompareTo(a.Prefix.Length));
    }

    /// <summary>
    /// Потоки без файла (например, TTS) сохраняют свою громкость.
    /// </summary>
    public SoundCategory Resolve(string file)
    {
        if (!file.StartsWith("/Audio/", StringComparison.Ordinal))
            return SoundCategory.Ignore;

        if (_files.TryGetValue(file, out var exact))
            return exact;

        foreach (var (prefix, category) in _paths)
        {
            if (file.StartsWith(prefix, StringComparison.Ordinal))
                return category;
        }

        return SoundCategory.Effects;
    }

    public void SetGain(SoundCategory category, float gain)
    {
        if (!float.IsFinite(gain) || gain >= 1f)
            _gains.Remove(category);
        else
            _gains[category] = MathF.Max(gain, 0f);
    }

    public float GetGain(SoundCategory category, float volume, bool global)
    {
        var gain = SharedAudioSystem.VolumeToGain(volume);
        // У локального потока Global выставляется после ComponentInit.
        if (global && category == SoundCategory.Effects)
            return gain;

        return _gains.TryGetValue(category, out var multiplier) ? gain * multiplier : gain;
    }
}
