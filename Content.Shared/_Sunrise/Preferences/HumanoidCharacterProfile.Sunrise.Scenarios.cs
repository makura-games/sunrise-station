using Content.Shared._Sunrise.Scenarios;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>
    /// Есть ли у сценария свой набор приоритетов. Без него действуют приоритеты обычной станции.
    /// </summary>
    public bool HasScenarioJobPriorities(ProtoId<ScenarioPrototype> scenario)
    {
        return SunriseProfile.ScenarioJobPriorities.ContainsKey(scenario);
    }

    /// <summary>
    /// Возвращает действующие приоритеты сценария: свой набор или приоритеты обычной станции.
    /// </summary>
    public IReadOnlyDictionary<ProtoId<JobPrototype>, JobPriority> GetScenarioJobPriorities(
        ProtoId<ScenarioPrototype> scenario)
    {
        return SunriseProfile.ScenarioJobPriorities.TryGetValue(scenario, out var own) ? own : _jobPriorities;
    }

    /// <summary>
    /// Заменяет весь набор приоритетов сценария.
    /// </summary>
    public HumanoidCharacterProfile WithScenarioJobPriorities(
        ProtoId<ScenarioPrototype> scenario,
        Dictionary<ProtoId<JobPrototype>, JobPriority> priorities)
    {
        return new(this) { SunriseProfile = SunriseProfile.WithScenarioJobPriorities(scenario, priorities) };
    }

    /// <summary>
    /// Меняет приоритет одной роли в сценарии. Первая правка копирует приоритеты обычной станции в свой набор сценария.
    /// </summary>
    public HumanoidCharacterProfile WithScenarioJobPriority(
        ScenarioPrototype scenario,
        ProtoId<JobPrototype> jobId,
        JobPriority priority,
        IPrototypeManager prototype)
    {
        var priorities = new Dictionary<ProtoId<JobPrototype>, JobPriority>();
        foreach (var (job, value) in GetScenarioJobPriorities(scenario.ID))
        {
            if (!scenario.AllowsJob(job, prototype))
                continue;

            // Высокий приоритет в наборе может быть только один.
            priorities[job] = priority == JobPriority.High && value == JobPriority.High
                ? JobPriority.Medium
                : value;
        }

        if (priority == JobPriority.Never)
            priorities.Remove(jobId);
        else
            priorities[jobId] = priority;

        return WithScenarioJobPriorities(scenario.ID, priorities);
    }

    /// <summary>
    /// Удаляет свой набор сценария и возвращает его к приоритетам обычной станции.
    /// </summary>
    public HumanoidCharacterProfile WithoutScenarioJobPriorities(ProtoId<ScenarioPrototype> scenario)
    {
        return new(this) { SunriseProfile = SunriseProfile.WithoutScenarioJobPriorities(scenario) };
    }

    /// <summary>
    /// Возвращает профиль, в котором обычные приоритеты заменены набором сценария.
    /// Только для раунда и предпросмотра: сохранённый результат затрёт приоритеты обычной станции.
    /// </summary>
    public HumanoidCharacterProfile ForScenario(ProtoId<ScenarioPrototype> scenario)
    {
        if (!SunriseProfile.ScenarioJobPriorities.TryGetValue(scenario, out var own))
            return this;

        return new(this) { _jobPriorities = new(own) };
    }
}
