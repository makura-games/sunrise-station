using Content.Shared._Sunrise.Scenarios;
using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>
    /// Включает сценарии раунда. Если выключено, все раунды проходят на обычной станции.
    /// </summary>
    public static readonly CVarDef<bool> ScenarioEnabled =
        CVarDef.Create("scenario.enabled", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Запускать ли в лобби голосование за сценарий перед голосованиями за карту и режим.
    /// </summary>
    public static readonly CVarDef<bool> ScenarioVoteEnabled =
        CVarDef.Create("scenario.vote_enabled", false, CVar.SERVERONLY);

    /// <summary>
    /// Длительность голосования за сценарий в секундах.
    /// </summary>
    public static readonly CVarDef<int> ScenarioVoteDuration =
        CVarDef.Create("scenario.vote_duration", 30, CVar.SERVERONLY);

    /// <summary>
    /// ID сценария, который действует без команды и голосования.
    /// </summary>
    public static readonly CVarDef<string> ScenarioDefault =
        CVarDef.Create("scenario.default", ScenarioPrototype.OrdinaryStation.Id, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// ID сценария текущего раунда для клиентов. Сервер только записывает его, менять вручную бесполезно.
    /// </summary>
    public static readonly CVarDef<string> ScenarioCurrent =
        CVarDef.Create("scenario.current", ScenarioPrototype.OrdinaryStation.Id, CVar.SERVER | CVar.REPLICATED);
}
