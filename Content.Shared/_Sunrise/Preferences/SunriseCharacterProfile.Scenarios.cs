using Content.Shared._Sunrise.Scenarios;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Preferences;

public sealed partial class SunriseCharacterProfile
{
    [DataField]
    private Dictionary<ProtoId<ScenarioPrototype>, Dictionary<ProtoId<JobPrototype>, JobPriority>> _scenarioJobPriorities = new();

    /// <summary>
    /// Свои наборы приоритетов ролей по сценариям. Без набора действуют приоритеты обычной станции.
    /// </summary>
    public IReadOnlyDictionary<ProtoId<ScenarioPrototype>, Dictionary<ProtoId<JobPrototype>, JobPriority>> ScenarioJobPriorities
        => _scenarioJobPriorities;

    /// <summary>
    /// Заменяет весь набор приоритетов сценария.
    /// </summary>
    public SunriseCharacterProfile WithScenarioJobPriorities(
        ProtoId<ScenarioPrototype> scenario,
        Dictionary<ProtoId<JobPrototype>, JobPriority> priorities)
    {
        var result = new SunriseCharacterProfile(this);
        result._scenarioJobPriorities[scenario] = new(priorities);
        return result;
    }

    /// <summary>
    /// Удаляет набор сценария, и для него снова действуют приоритеты обычной станции.
    /// </summary>
    public SunriseCharacterProfile WithoutScenarioJobPriorities(ProtoId<ScenarioPrototype> scenario)
    {
        var result = new SunriseCharacterProfile(this);
        result._scenarioJobPriorities.Remove(scenario);
        return result;
    }

    /// <summary>
    /// Переносит настройки ролей из другого профиля: рандомизация меняет персонажа, а не предпочтения игрока.
    /// </summary>
    public SunriseCharacterProfile WithJobSettings(SunriseCharacterProfile other)
    {
        return new(this)
        {
            _jobAlternativeTitles = new(other._jobAlternativeTitles),
            _scenarioJobPriorities = other.CloneScenarioJobPriorities(),
        };
    }

    private Dictionary<ProtoId<ScenarioPrototype>, Dictionary<ProtoId<JobPrototype>, JobPriority>> CloneScenarioJobPriorities()
    {
        var clone = new Dictionary<ProtoId<ScenarioPrototype>, Dictionary<ProtoId<JobPrototype>, JobPriority>>();
        foreach (var (scenario, priorities) in _scenarioJobPriorities)
        {
            // Изменённый клиент может прислать null вместо набора.
            if (priorities is not null)
                clone[scenario] = new(priorities);
        }

        return clone;
    }

    private Dictionary<ProtoId<ScenarioPrototype>, Dictionary<ProtoId<JobPrototype>, JobPriority>> GetValidScenarioJobPriorities(
        IPrototypeManager prototype)
    {
        var validScenarios = new Dictionary<ProtoId<ScenarioPrototype>, Dictionary<ProtoId<JobPrototype>, JobPriority>>();
        foreach (var (scenarioId, priorities) in _scenarioJobPriorities)
        {
            if (!prototype.TryIndex(scenarioId, out var scenario) || !scenario.HasOwnPriorities)
                continue;

            var valid = new Dictionary<ProtoId<JobPrototype>, JobPriority>();
            var hasHigh = false;
            foreach (var (jobId, priority) in priorities)
            {
                if (priority is not (JobPriority.Low or JobPriority.Medium or JobPriority.High) ||
                    !prototype.TryIndex(jobId, out var job) ||
                    !job.SetPreference ||
                    !scenario.AllowsJob(jobId, prototype))
                {
                    continue;
                }

                valid[jobId] = priority == JobPriority.High && hasHigh ? JobPriority.Medium : priority;
                hasHigh |= priority == JobPriority.High;
            }

            // Пустой набор в БД не хранится, поэтому после сохранения он равен наследованию.
            if (valid.Count > 0)
                validScenarios[scenarioId] = valid;
        }

        return validScenarios;
    }

    private bool ScenarioJobPrioritiesEqual(SunriseCharacterProfile other)
    {
        if (_scenarioJobPriorities.Count != other._scenarioJobPriorities.Count)
            return false;

        foreach (var (scenario, priorities) in _scenarioJobPriorities)
        {
            if (!other._scenarioJobPriorities.TryGetValue(scenario, out var otherPriorities) ||
                priorities.Count != otherPriorities.Count)
            {
                return false;
            }

            foreach (var (job, priority) in priorities)
            {
                if (!otherPriorities.TryGetValue(job, out var otherPriority) || priority != otherPriority)
                    return false;
            }
        }

        return true;
    }
}
