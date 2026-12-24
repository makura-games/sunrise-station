using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._Sunrise.GameTicking.Events;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Events;
using Content.Server.Maps;
using Content.Shared._Sunrise.Scenarios;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Scenarios;

/// <summary>
/// Выбирает сценарий раунда и закрепляет его, когда сервер готовит карты.
/// Пока сценарии выключены, все раунды проходят на обычной станции по настройкам сервера.
/// </summary>
public sealed partial class ScenarioSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameMapManager _gameMap = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private SharedMapSystem _map = default!;

    /// <summary>
    /// На сколько раундов ещё хватает явного выбора. Ноль значит, что действует сценарий по умолчанию.
    /// </summary>
    private int _roundsLeft;

    private bool _roundStarted;

    /// <summary>
    /// Сценарий, под который подобран текущий режим.
    /// </summary>
    private ProtoId<ScenarioPrototype> _presetScenario = ScenarioPrototype.OrdinaryStation;

    /// <summary>
    /// Сценарий следующего раунда.
    /// </summary>
    public ProtoId<ScenarioPrototype> Selected { get; private set; } = ScenarioPrototype.OrdinaryStation;

    /// <summary>
    /// Сценарий идущего раунда. В лобби он пуст, пока сервер не начал готовить карты.
    /// </summary>
    public ProtoId<ScenarioPrototype>? Active { get; private set; }

    /// <summary>
    /// Выбран ли сценарий явно: командой, голосованием или после сорванного старта.
    /// </summary>
    public bool HasChoice => _roundsLeft > 0;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundLobbyReadyEvent>(OnRoundLobbyReady);
        SubscribeLocalEvent<BeforeGamePresetRulesAddedEvent>(OnBeforeGamePresetRulesAdded);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStarted);

        Subs.CVar(_cfg, SunriseCCVars.ScenarioEnabled, OnScenarioEnabledChanged);
    }

    private void OnRoundLobbyReady(ref RoundLobbyReadyEvent ev)
    {
        if (!_roundStarted &&
            Active is { } failed &&
            failed != ScenarioPrototype.OrdinaryStation &&
            (!HasChoice || Selected == failed))
        {
            // Повтор или новое голосование могли бы зациклить сорванный старт.
            Selected = ScenarioPrototype.OrdinaryStation;
            _roundsLeft = 1;

            Log.Warning($"Round with scenario {failed} did not start, the next one uses {Selected}");
            _chat.SendAdminAnnouncement(Loc.GetString("sunrise-scenario-start-failed", ("scenario", GetName(failed))));
        }
        else if (!HasChoice)
        {
            Selected = GetDefaultScenario();
        }

        Active = null;
        _roundStarted = false;
        ApplySelection();
    }

    private void OnBeforeGamePresetRulesAdded(ref BeforeGamePresetRulesAddedEvent ev)
    {
        if (GetRound(ActivateScenario()) is not { } round)
            return;

        DeleteEndedRules();

        foreach (var rule in round.Rules)
        {
            _ticker.AddFilteredGameRule(rule);
        }
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        // Раунд без режима обходится без события о правилах.
        ActivateScenario();
    }

    private void OnRoundStarted(RoundStartedEvent ev)
    {
        _roundStarted = true;
    }

    private void OnScenarioEnabledChanged(bool enabled)
    {
        _roundsLeft = 0;
        Selected = GetDefaultScenario();
        ApplySelection();
    }

    /// <summary>
    /// Возвращает сценарий идущего раунда, а в лобби тот, по которому раунд начался бы сейчас.
    /// </summary>
    public ProtoId<ScenarioPrototype> GetRoundScenario()
    {
        if (Active is { } active)
            return active;

        var scenario = GetLobbyScenario();
        return _gameMap.GetSelectedMap() != null || HasMapForRound(scenario)
            ? scenario
            : ScenarioPrototype.OrdinaryStation;
    }

    /// <summary>
    /// Возвращает сценарий раунда, для которого сейчас выбирают карту и режим.
    /// </summary>
    public ProtoId<ScenarioPrototype> GetUpcomingScenario()
    {
        return _map.MapExists(_ticker.DefaultMap) ? Selected : GetRoundScenario();
    }

    /// <summary>
    /// Проверяет, можно ли сейчас выбрать сценарий.
    /// </summary>
    public bool CanSelect(ProtoId<ScenarioPrototype> scenario, [NotNullWhen(false)] out string? reason)
    {
        reason = null;

        if (!_cfg.GetCVar(SunriseCCVars.ScenarioEnabled))
        {
            reason = Loc.GetString("sunrise-scenario-select-disabled");
        }
        else if (!ProtoMan.HasIndex(scenario))
        {
            reason = Loc.GetString("sunrise-scenario-select-unknown", ("id", scenario.Id));
        }
        else if (GetRound(scenario)?.MapPool is { } mapPool && !GetEligibleMaps(mapPool).Any())
        {
            reason = Loc.GetString("sunrise-scenario-select-no-map",
                ("scenario", GetName(scenario)),
                ("players", _player.PlayerCount));
        }

        return reason == null;
    }

    /// <summary>
    /// Выбирает сценарий. Если карты текущего раунда уже загружены, выбор действует со следующего раунда.
    /// </summary>
    /// <param name="scenario">Сценарий.</param>
    /// <param name="rounds">Сколько раундов подряд действует выбор, не меньше одного.</param>
    /// <param name="reason">Причина отказа для показа игроку.</param>
    public bool TrySelect(ProtoId<ScenarioPrototype> scenario, int rounds, [NotNullWhen(false)] out string? reason)
    {
        if (!CanSelect(scenario, out reason))
            return false;

        Selected = scenario;
        _roundsLeft = rounds;
        ApplySelection();
        return true;
    }

    /// <summary>
    /// Подгоняет режим под сценарий карты, которую выбрали командой.
    /// Без этого режим сменился бы только при подготовке раунда, вместе с тем, что задали уже после карты.
    /// </summary>
    public void FitToSelectedMap()
    {
        if (Active != null)
            return;

        FitPreset(GetLobbyScenario());
        UpdateCurrentCVar();
    }

    /// <summary>
    /// Запоминает, для какого сценария проголосовали за текущий режим.
    /// </summary>
    public void SetPresetScenario(ProtoId<ScenarioPrototype> scenario)
    {
        _presetScenario = scenario;
    }

    /// <summary>
    /// Возвращает переведённое название сценария.
    /// </summary>
    public string GetName(ProtoId<ScenarioPrototype> scenario)
    {
        return ProtoMan.TryIndex(scenario, out var prototype) ? Loc.GetString(prototype.Name) : scenario.Id;
    }

    /// <summary>
    /// Закрепляет сценарий за раундом. Запасные режимы его уже не меняют.
    /// </summary>
    private ProtoId<ScenarioPrototype> ActivateScenario()
    {
        if (Active is { } active)
            return active;

        var scenario = GetRoundScenario();
        Active = scenario;

        if (scenario != Selected)
            ReportReplacement(scenario);

        if (scenario != _presetScenario)
            FitPreset(scenario);

        if (HasChoice)
            _roundsLeft--;

        if (!HasChoice)
            Selected = GetDefaultScenario();

        UpdateCurrentCVar();
        return scenario;
    }

    private void ReportReplacement(ProtoId<ScenarioPrototype> scenario)
    {
        var message = _gameMap.GetSelectedMap() is { } map
            ? Loc.GetString("sunrise-scenario-replaced-by-map",
                ("map", map.MapName),
                ("selected", GetName(Selected)),
                ("scenario", GetName(scenario)))
            : Loc.GetString("sunrise-scenario-replaced-no-map",
                ("selected", GetName(Selected)),
                ("players", _player.PlayerCount));

        Log.Warning($"Scenario {Selected} was replaced with {scenario} while preparing the round");
        _chat.SendAdminAnnouncement(message);
    }

    /// <summary>
    /// Подгоняет карту и режим под выбранный сценарий, пока раунд ещё не готовится.
    /// </summary>
    private void ApplySelection()
    {
        if (Active != null)
            return;

        // Карта другого сценария вернула бы его при подготовке раунда.
        if (_gameMap.GetSelectedMap() is { } map && GetMapScenario(map) != Selected)
            _gameMap.ClearSelectedMap();

        FitToSelectedMap();
    }

    /// <summary>
    /// Меняет режим, если он не подходит сценарию или остался от другого сценария.
    /// </summary>
    private void FitPreset(ProtoId<ScenarioPrototype> scenario)
    {
        var previous = _presetScenario;
        _presetScenario = scenario;

        var preset = _ticker.Preset;

        if (GetRound(scenario) is { DefaultPreset: { } defaultPreset } round)
        {
            if (preset == null || !HasPreset(round, preset))
                _ticker.SetGamePreset(defaultPreset, resetDelay: 1);

            return;
        }

        if (previous != scenario &&
            preset != null &&
            GetRound(previous) is { } previousRound &&
            HasPreset(previousRound, preset) &&
            !IsServerPreset(preset))
        {
            _ticker.ResetGamePreset();
        }
    }

    private void UpdateCurrentCVar()
    {
        string current = Active ?? GetLobbyScenario();
        if (_cfg.GetCVar(SunriseCCVars.ScenarioCurrent) != current)
            _cfg.SetCVar(SunriseCCVars.ScenarioCurrent, current);
    }

    private void DeleteEndedRules()
    {
        // Завершённые правила сорванного режима тоже считают игроков и отменили бы любой запасной режим.
        var ended = new List<EntityUid>();
        var query = EntityQueryEnumerator<EndedGameRuleComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            ended.Add(uid);
        }

        foreach (var uid in ended)
        {
            Del(uid);
        }
    }

    /// <summary>
    /// Возвращает сценарий для следующей загрузки карт. Уже выбранная карта важнее выбранного сценария.
    /// </summary>
    private ProtoId<ScenarioPrototype> GetLobbyScenario()
    {
        if (!_cfg.GetCVar(SunriseCCVars.ScenarioEnabled))
            return ScenarioPrototype.OrdinaryStation;

        return _gameMap.GetSelectedMap() is { } map ? GetMapScenario(map) : Selected;
    }

    private ProtoId<ScenarioPrototype> GetDefaultScenario()
    {
        if (!_cfg.GetCVar(SunriseCCVars.ScenarioEnabled))
            return ScenarioPrototype.OrdinaryStation;

        ProtoId<ScenarioPrototype> scenario = _cfg.GetCVar(SunriseCCVars.ScenarioDefault);
        if (ProtoMan.HasIndex(scenario))
            return scenario;

        Log.Warning($"Unknown default scenario {scenario}, using {ScenarioPrototype.OrdinaryStation}");
        return ScenarioPrototype.OrdinaryStation;
    }
}
