using Content.Server._Sunrise.Scenarios;
using Content.Shared.Preferences;

// ReSharper disable once CheckNamespace
namespace Content.Server.GameTicking;

public sealed partial class GameTicker
{
    [Dependency] private ScenarioSystem _scenario = default!;

    /// <summary>
    /// Возвращает профиль с приоритетами ролей сценария текущего раунда. Сохранять результат в настройки игрока нельзя.
    /// </summary>
    public HumanoidCharacterProfile GetRoundProfile(HumanoidCharacterProfile profile)
    {
        return profile.ForScenario(_scenario.GetRoundScenario());
    }
}
