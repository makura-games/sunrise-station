using System.Collections.Frozen;
using System.Linq;
using Content.Shared._Sunrise.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Client._Sunrise.Audio;

/// <summary>
/// Правила выбора категории и независимые от сервера линейные множители громкости.
/// </summary>
internal sealed class SoundCategoryMixer
{
    private readonly Dictionary<string, Rule> _rules = new(StringComparer.Ordinal);
    private readonly List<(string Prefix, Rule Rule)> _prefixes = new();
    private readonly Dictionary<SoundCategory, float> _gains = new();

    public bool Active => _gains.Count != 0;

    public void ClearRules()
    {
        _rules.Clear();
        _prefixes.Clear();
    }

    /// <summary>
    /// Возвращает false, если для пути уже действует другое правило. Первое правило при этом сохраняется.
    /// </summary>
    public bool TryAddPath(string path, Rule rule, out Rule existing)
    {
        // Один файл может повторяться в нескольких коллекциях с одинаковым правилом.
        if (_rules.TryGetValue(path, out existing))
            return existing.Category == rule.Category && existing.SourceComponents.SetEquals(rule.SourceComponents);

        _rules.Add(path, rule);
        if (path.EndsWith('/'))
            _prefixes.Add((path, rule));

        return true;
    }

    public void SortPrefixes()
    {
        _prefixes.Sort(static (a, b) => b.Prefix.Length.CompareTo(a.Prefix.Length));
    }

    /// <summary>
    /// Потоки без файла (например, TTS) сохраняют свою громкость.
    /// </summary>
    public Rule Resolve(string file)
    {
        if (!file.StartsWith("/Audio/", StringComparison.Ordinal))
            return new Rule(SoundCategory.Ignore, FrozenSet<ComponentRegistration>.Empty);

        if (_rules.TryGetValue(file, out var exact))
            return exact;

        foreach (var (prefix, rule) in _prefixes)
        {
            if (file.StartsWith(prefix, StringComparison.Ordinal))
                return rule;
        }

        return new Rule(SoundCategory.Effects, FrozenSet<ComponentRegistration>.Empty);
    }

    public void SetGain(SoundCategory category, float gain)
    {
        if (!float.IsFinite(gain) || gain >= 1f)
            _gains.Remove(category);
        else
            _gains[category] = MathF.Max(gain, 0f);
    }

    public float GetGain(SoundCategory category, float volume)
    {
        var gain = SharedAudioSystem.VolumeToGain(volume);
        return _gains.TryGetValue(category, out var multiplier) ? gain * multiplier : gain;
    }

    internal readonly record struct Rule(SoundCategory Category, FrozenSet<ComponentRegistration> SourceComponents)
    {
        public override string ToString()
        {
            return $"{Category} [{string.Join(", ", SourceComponents.Select(component => component.Name))}]";
        }

    }
}
