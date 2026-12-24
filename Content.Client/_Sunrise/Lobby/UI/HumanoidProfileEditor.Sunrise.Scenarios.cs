using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared._Sunrise.Scenarios;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    // SetProfile вызывается и после сохранения, поэтому открытая вкладка там не сбрасывается.
    private ProtoId<ScenarioPrototype> _currentScenario = ScenarioPrototype.OrdinaryStation;

    private void InitializeSunriseScenarios()
    {
        ScenarioSelector.OnScenarioSelected += SelectSunriseScenario;
        ScenarioSelector.OnReset += ResetSunriseScenario;
        UpdateSunriseScenarioTabs();
    }

    /// <summary>
    /// Обновляет вкладки сценариев и список ролей после смены CVar или прототипов.
    /// </summary>
    public void RefreshSunriseScenarios()
    {
        UpdateSunriseScenarioTabs();
        RefreshJobs();
        ReloadPreview();
    }

    private void SelectSunriseScenario(ProtoId<ScenarioPrototype> scenario)
    {
        _currentScenario = scenario;
        UpdateSunriseScenarioHint();
        RefreshJobs();
        ReloadPreview();
    }

    private void ResetSunriseScenario()
    {
        Profile = Profile?.WithoutScenarioJobPriorities(_currentScenario);
        UpdateSunriseScenarioHint();
        UpdateJobPriorities();
        ReloadPreview();
    }

    private void UpdateSunriseScenarioTabs()
    {
        var scenarios = _prototypeManager.EnumeratePrototypes<ScenarioPrototype>()
            .OrderBy(scenario => scenario.Order)
            .ThenBy(scenario => scenario.ID)
            .ToList();

        ScenarioSelector.Visible = _cfgManager.GetCVar(SunriseCCVars.ScenarioEnabled) &&
                                   scenarios.Any(scenario => scenario.HasOwnPriorities);

        if (!ScenarioSelector.Visible || scenarios.All(scenario => scenario.ID != _currentScenario))
            _currentScenario = ScenarioPrototype.OrdinaryStation;

        ScenarioSelector.SetScenarios(scenarios, _currentScenario);
        UpdateSunriseScenarioHint();
    }

    private void UpdateSunriseScenarioHint()
    {
        ScenarioSelector.UpdateHint(_currentScenario, Profile?.HasScenarioJobPriorities(_currentScenario) == true);
    }

    private JobPriority GetSunriseJobPriority(ProtoId<JobPrototype> job)
    {
        return Profile?.GetScenarioJobPriorities(_currentScenario).GetValueOrDefault(job, JobPriority.Never) ??
               JobPriority.Never;
    }

    private void SetSunriseJobPriority(ProtoId<JobPrototype> job, JobPriority priority)
    {
        Profile = TryGetCurrentScenario(out var scenario)
            ? Profile?.WithScenarioJobPriority(scenario, job, priority, _prototypeManager)
            : Profile?.WithJobPriority(job, priority);

        UpdateSunriseScenarioHint();
    }

    private bool IsSunriseJobVisible(ProtoId<JobPrototype> job)
    {
        if (TryGetCurrentScenario(out var current))
            return current.AllowsJob(job, _prototypeManager);

        // Проверка не зависит от CVar: ролей сценариев на обычной станции нет и при выключенной системе.
        return !ScenarioPrototype.IsForeignJob(job, ScenarioPrototype.OrdinaryStation, _prototypeManager);
    }

    private bool IsSunriseDepartmentVisible(DepartmentPrototype department)
    {
        return department.Roles.Any(IsSunriseJobVisible);
    }

    /// <summary>
    /// Возвращает сценарий открытой вкладки. False для обычной станции: она правит основные приоритеты профиля.
    /// </summary>
    private bool TryGetCurrentScenario([NotNullWhen(true)] out ScenarioPrototype? scenario)
    {
        return _prototypeManager.TryIndex(_currentScenario, out scenario) && scenario.HasOwnPriorities;
    }
}
