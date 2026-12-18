using System.Linq;
using Content.Server._Sunrise.Voting.Modules;
using Content.Server._Sunrise.Voting.Prototypes;
using Content.Server._Sunrise.Presets;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Robust.Shared.Player;
using Robust.Shared.Random;

// ReSharper disable once CheckNamespace
namespace Content.Server.Voting.Managers;

/// <summary>
/// Часть реализует категории, цикл выбора пресетов и переход к голосованию за карту.
/// </summary>
public sealed partial class VoteManager
{
    private readonly PresetVoteCycle _presetVoteCycle = new();

    private bool TryCreateSunrisePresetVote(ICommonSession? initiator)
    {
        Logger.Info($"[LustVote] Starting Lust preset vote. Players: {_playerManager.PlayerCount}; selected this cycle: [{string.Join(", ", _presetVoteCycle.SelectedPresetIds)}].");

        if (!_prototypeManager.TryIndex<GameVotingPoolPrototype>(_cfg.GetCVar(SunriseCCVars.GameVotingPool), out var votePrototype))
        {
            Logger.Warning($"[LustVote] Vote prototype '{_cfg.GetCVar(SunriseCCVars.GameVotingPool)}' was not found; no preset vote will be created.");
            return false;
        }

        var categories = GetPresetCategories(votePrototype);
        Logger.Info($"[LustVote] Main preset pools produced {categories.Count} available categories: [{string.Join(", ", categories.Keys)}].");

        if (categories.Count == 0)
        {

            if (_presetVoteCycle.SelectedPresetIds.Count > 0)
            {
                Logger.Info($"[LustVote] SpecialPreset has no eligible modes. Resetting cycle history: [{string.Join(", ", _presetVoteCycle.SelectedPresetIds)}].");
                _presetVoteCycle.Reset();
                categories = GetPresetCategories(votePrototype);
                Logger.Info($"[LustVote] After cycle reset, {categories.Count} main categories are available: [{string.Join(", ", categories.Keys)}].");
            }
        }

        switch (categories.Count)
        {
            case 0:
                Logger.Warning("[LustVote] No eligible Lust vote categories remain; no preset vote will be created.");
                return true;
            case 1:
                Logger.Info($"[LustVote] Automatically selecting the only available category '{categories.First().Key}'.");
                _chatManager.DispatchServerAnnouncement(Loc.GetString(
                    "ui-vote-preset-category-auto-set",
                    ("category", Loc.GetString(categories.First().Key))));
                CreateSunrisePresetStage(categories.First().Value, initiator);
                return true;
        }

        var options = CreateVoteOptions(Loc.GetString("ui-vote-preset-category-title"), initiator);
        foreach (var category in categories.Keys)
            options.Options.Add((Loc.GetString(category), category));

        Logger.Info($"[LustVote] Starting category vote with options: [{string.Join(", ", categories.Keys)}].");
        var vote = CreateVote(options);
        vote.OnFinished += (_, args) =>
        {
            var category = args.Winner as string ?? (string) _random.Pick(args.Winners);
            Logger.Info($"[LustVote] Category vote finished. Winner: '{category}'.");
            CreateSunrisePresetStage(categories[category], initiator);
        };

        return true;
    }

    private bool CanCallSunrisePresetVote()
    {

        if (!_prototypeManager.TryIndex<GameVotingPoolPrototype>(_cfg.GetCVar(SunriseCCVars.GameVotingPool), out var votePrototype))
            return false;

        var ticker = _entityManager.System<GameTicker>();
        var categories = GetPresetCategories(votePrototype);
        var presetIds = categories.Values
            .SelectMany(presets => presets)
            .Select(preset => preset.ID)
            .Distinct()
            .ToList();

        if (presetIds.Count == 0)
            return _presetVoteCycle.SelectedPresetIds.Count > 0;

        return presetIds.Count > 1 || presetIds[0] != ticker.Preset?.ID;
    }

    private Dictionary<string, List<GamePresetPrototype>> GetPresetCategories(GameVotingPoolPrototype votePrototype)
    {
        var ticker = _entityManager.System<GameTicker>();
        var playerCount = _playerManager.PlayerCount;
        var ignorePlayerLimits = _cfg.GetCVar(SunriseCCVars.IgnorePresetPlayerLimits);
        var presetPoolId = _cfg.GetCVar(SunriseCCVars.GameVotingPool);
        _prototypeManager.TryIndex<GamePresetPoolPrototype>(presetPoolId, out var presetPool);
        var categories = new Dictionary<string, List<GamePresetPrototype>>();

        if (!AreConditionsSatisfied(votePrototype.Conditions))
        {
            Logger.Debug($"[LustVote] Voting pool '{votePrototype.ID}' is unavailable: conditions are not satisfied.");
            return categories;
        }

        var categoryIds = votePrototype.Categories.Keys
            .Concat(votePrototype.PresetPools.Keys)
            .Distinct();

        foreach (var category in categoryIds)
        {
            var presetIds = new HashSet<string>();

            if (votePrototype.Categories.TryGetValue(category, out var configuredPresetIds))
                presetIds.UnionWith(configuredPresetIds);

            if (votePrototype.PresetPools.TryGetValue(category, out var votingCategories))
            {
                foreach (var votingCategory in votingCategories)
                {
                    if (!AreConditionsSatisfied(votingCategory.Conditions))
                    {
                        Logger.Debug($"[LustVote] Category '{category}' skipped: conditions are not satisfied.");
                        continue;
                    }

                    foreach (var categoryPresetPoolId in votingCategory.Pools)
                    {
                        if (!_prototypeManager.TryIndex(categoryPresetPoolId, out var categoryPool))
                        {
                            Logger.Warning($"Could not find game preset pool '{categoryPresetPoolId}' for Lust vote category '{category}'.");
                            continue;
                        }

                        var poolPresets = ticker.GetEligibleVotePresets(
                            categoryPool.Presets,
                            playerCount,
                            _presetVoteCycle.SelectedPresetIds);
                        presetIds.UnionWith(poolPresets.Keys);
                    }
                }
            }

            var presets = _presetVoteCycle.GetAvailablePresetIds(presetIds)
                .Select(ticker.FindGamePreset)
                .Where(preset =>
                {
                    if (preset == null)
                        return false;

                    if (ignorePlayerLimits)
                        return true;

                    if ((preset.MinPlayers != null && playerCount < preset.MinPlayers) ||
                        (preset.MaxPlayers != null && playerCount > preset.MaxPlayers))
                    {
                        return false;
                    }

                    return presetPool == null ||
                           !presetPool.Presets.TryGetValue(preset.ID, out var limits) ||
                           ticker.IsPlayerCountWithinLimits(limits, playerCount);
                })
                .Cast<GamePresetPrototype>()
                .DistinctBy(preset => preset.ID)
                .ToList();

            if (presets.Count > 0)
                categories[category] = presets;

            Logger.Debug($"[LustVote] Category '{category}' has {presets.Count} eligible modes after player limits and cycle filtering: [{string.Join(", ", presets.Select(preset => preset.ID))}].");
        }

        return categories;
    }

    private void CreateSunrisePresetStage(IReadOnlyList<GamePresetPrototype> presets, ICommonSession? initiator)
    {
        Logger.Info($"[LustVote] Preparing mode selection from {presets.Count} candidates: [{string.Join(", ", presets.Select(preset => preset.ID))}].");
        if (presets.Count == 1)
        {
            SetPresetAndStartMapVote(presets[0], initiator);
            return;
        }

        var options = CreateVoteOptions(Loc.GetString("ui-vote-gamemode-title"), initiator);
        foreach (var preset in presets)
        {
            options.Options.Add((Loc.GetString(preset.ModeTitle), preset.ID));
        }

        var vote = CreateVote(options);
        vote.OnFinished += (_, args) =>
        {
            var presetId = args.Winner as string ?? (string) _random.Pick(args.Winners);
            Logger.Info($"[LustVote] Mode vote finished. Winner: '{presetId}'.");
            if (_entityManager.System<GameTicker>().FindGamePreset(presetId) is { } preset)
                SetPresetAndStartMapVote(preset, initiator);
        };
    }

    private void SetPresetAndStartMapVote(GamePresetPrototype preset, ICommonSession? initiator)
    {
        _presetVoteCycle.MarkSelected(preset.ID);
        Logger.Info($"[LustVote] Selected mode '{preset.ID}'. Cycle history is now [{string.Join(", ", _presetVoteCycle.SelectedPresetIds)}]. Starting map vote.");
        _entityManager.System<GameTicker>().SetGamePreset(preset);
        _chatManager.DispatchServerAnnouncement(Loc.GetString(
            "ui-vote-preset-selected",
            ("preset", Loc.GetString(preset.ModeTitle))));
        CreateStandardVote(initiator, Content.Shared.Voting.StandardVoteType.Map);
    }

    private VoteOptions CreateVoteOptions(string title, ICommonSession? initiator)
    {
        var alone = _playerManager.PlayerCount == 1 && initiator != null;
        var options = new VoteOptions
        {
            Title = title,
            Duration = TimeSpan.FromSeconds(_cfg.GetCVar(alone ? CCVars.VoteTimerAlone : CCVars.VoteTimerPreset)),
            DisplayVotes = _cfg.GetCVar(SunriseCCVars.ShowPresetVotes)
        };

        WirePresetVoteInitiator(options, initiator);
        return options;
    }

    private bool AreConditionsSatisfied(IEnumerable<GamePresetPoolCondition> conditions)
    {
        foreach (var condition in conditions)
        {
            if (!condition.IsSatisfied(_cfg))
                return false;
        }

        return true;
    }
}
