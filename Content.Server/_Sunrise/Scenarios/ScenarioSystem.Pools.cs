using System.Linq;
using Content.Server._Sunrise.Presets;
using Content.Server.GameTicking.Presets;
using Content.Server.Maps;
using Content.Shared._Sunrise.Scenarios;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Scenarios;

public sealed partial class ScenarioSystem
{
    /// <summary>
    /// Возвращает пул карт сценария или null, если карты берутся из настроек сервера.
    /// </summary>
    public ProtoId<GameMapPoolPrototype>? GetMapPool()
    {
        // Без единой подходящей карты GameMapManager упал бы с ошибкой.
        var scenario = GetUpcomingScenario();
        return HasMapForRound(scenario) ? GetRound(scenario)?.MapPool : null;
    }

    /// <summary>
    /// Проверяет, нужно ли голосование за карту: у сценария с одной подходящей картой выбирать нечего.
    /// </summary>
    public bool HasMapChoice()
    {
        return GetMapPool() is not { } mapPool || GetEligibleMaps(mapPool).Count(_ticker.IsMapEligible) > 1;
    }

    /// <summary>
    /// Возвращает пул режимов сценария или null, если режимы берутся из настроек сервера.
    /// </summary>
    public ProtoId<GamePresetPoolPrototype>? GetPresetPool()
    {
        return GetRound(GetUpcomingScenario())?.PresetPool;
    }

    /// <summary>
    /// Проверяет, можно ли предлагать Рассказчика в голосовании за режим.
    /// </summary>
    public bool IsStorytellerAllowed()
    {
        return GetRound(GetUpcomingScenario()) is not { AllowStoryteller: false };
    }

    /// <summary>
    /// Возвращает запасные режимы идущего раунда или null, если они берутся из настроек сервера.
    /// </summary>
    public string[]? GetFallbackPresets()
    {
        if (Active is not { } active || GetRound(active) is not { FallbackPresets.Count: > 0 } round)
            return null;

        return round.FallbackPresets.Select(preset => preset.Id).ToArray();
    }

    /// <summary>
    /// Возвращает варианты голосования: обычную станцию и сценарии, которым сейчас хватает игроков и карт.
    /// </summary>
    public List<ScenarioPrototype> GetVoteOptions()
    {
        return GetScenarios().Where(CanVoteFor).ToList();
    }

    private bool CanVoteFor(ScenarioPrototype scenario)
    {
        if (scenario.ID == ScenarioPrototype.OrdinaryStation)
            return true;

        if (!scenario.Votable || !CanSelect(scenario, out _))
            return false;

        var players = _player.PlayerCount;
        return GetRound(scenario) is not { } round ||
               players >= (round.MinPlayers ?? 0) && players <= (round.MaxPlayers ?? int.MaxValue);
    }

    private ScenarioRoundPrototype? GetRound(ProtoId<ScenarioPrototype> scenario)
    {
        return ProtoMan.TryIndex<ScenarioRoundPrototype>(scenario.Id, out var round) ? round : null;
    }

    private IEnumerable<ScenarioPrototype> GetScenarios()
    {
        return ProtoMan.EnumeratePrototypes<ScenarioPrototype>()
            .OrderBy(scenario => scenario.Order)
            .ThenBy(scenario => scenario.ID);
    }

    /// <summary>
    /// Определяет, какому сценарию принадлежит карта.
    /// Если она есть в нескольких пулах, предпочитает выбранный сценарий, затем обычную станцию.
    /// </summary>
    private ProtoId<ScenarioPrototype> GetMapScenario(ProtoId<GameMapPrototype> map)
    {
        if (HasMap(Selected, map))
            return Selected;

        if (HasMap(ScenarioPrototype.OrdinaryStation, map))
            return ScenarioPrototype.OrdinaryStation;

        foreach (var scenario in GetScenarios())
        {
            if (HasMap(scenario, map))
                return scenario;
        }

        return GetRound(Selected)?.MapPool == null ? Selected : ScenarioPrototype.OrdinaryStation;
    }

    private bool HasMap(ProtoId<ScenarioPrototype> scenario, ProtoId<GameMapPrototype> map)
    {
        ProtoId<GameMapPoolPrototype> poolId = GetRound(scenario)?.MapPool ?? _cfg.GetCVar(CCVars.GameMapPool);
        return ProtoMan.TryIndex(poolId, out var pool) && pool.Maps.Contains(map);
    }

    /// <summary>
    /// Проверяет, найдётся ли сценарию карта, которая подходит и числу игроков, и текущему режиму.
    /// </summary>
    private bool HasMapForRound(ProtoId<ScenarioPrototype> scenario)
    {
        return GetRound(scenario)?.MapPool is not { } mapPool || GetEligibleMaps(mapPool).Any(_ticker.IsMapEligible);
    }

    private IEnumerable<GameMapPrototype> GetEligibleMaps(ProtoId<GameMapPoolPrototype> poolId)
    {
        if (!ProtoMan.TryIndex(poolId, out var pool))
            yield break;

        var players = _player.PlayerCount;
        foreach (var mapId in pool.Maps)
        {
            if (ProtoMan.TryIndex(mapId, out var map) &&
                map.MinPlayers <= players &&
                map.MaxPlayers >= players &&
                map.Conditions.All(condition => condition.Check(map)))
            {
                yield return map;
            }
        }
    }

    private bool HasPreset(ScenarioRoundPrototype round, ProtoId<GamePresetPrototype> preset)
    {
        return round.DefaultPreset == preset ||
               round.FallbackPresets.Contains(preset) ||
               round.PresetPool is { } poolId &&
               ProtoMan.TryIndex(poolId, out var pool) &&
               pool.Presets.ContainsKey(preset);
    }

    private bool IsServerPreset(ProtoId<GamePresetPrototype> preset)
    {
        var poolId = _cfg.GetCVar(SunriseCCVars.GamePresetPool);
        return ProtoMan.TryIndex<GamePresetPoolPrototype>(poolId, out var pool) && pool.Presets.ContainsKey(preset);
    }
}
