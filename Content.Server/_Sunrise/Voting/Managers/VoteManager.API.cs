using System.Linq;
using System.Text;
using Content.Server._Sunrise.Voting.Prototypes;
using Content.Server._Sunrise.Presets;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Shared._Sunrise.SunriseCCVars;
using JetBrains.Annotations;

// ReSharper disable once CheckNamespace
namespace Content.Server.Voting.Managers;

public sealed partial class VoteManager
{
    /// <summary>
    /// Возвращает информацию о текущем статусе цикла и голосования в целом.
    /// Текущий выбранный прототип цикла, количество игроков, выбранный цикл и доступные категории.
    /// </summary>
    /// <returns></returns>
    [PublicAPI]
    public string GetSunrisePresetVoteStatus()
    {
        var builder = new StringBuilder();
        var votePrototypeId = _cfg.GetCVar(SunriseCCVars.GameVotingPool);
        var playerCount = _playerManager.PlayerCount;

        builder.AppendLine($"Vote prototype: {votePrototypeId}");
        builder.AppendLine($"Players: {playerCount}");
        builder.AppendLine($"Selected this cycle: [{string.Join(", ", _presetVoteCycle.SelectedPresetIds.OrderBy(id => id))}]");

        if (_prototypeManager.TryIndex<GameVotingPoolPrototype>(votePrototypeId, out var votePrototype))
        {
            var categories = GetPresetCategories(votePrototype);
            builder.AppendLine($"Available categories: {categories.Count}");
            foreach (var (category, presets) in categories)
            {
                builder.AppendLine($"- {category}: [{string.Join(", ", presets.Select(preset => preset.ID))}]");
            }
        }
        else
        {
            builder.AppendLine("Configured vote prototype was not found.");
        }

        return builder.ToString();
    }

    /// <summary>
    /// Создаёт голосование.
    /// </summary>
    /// <returns></returns>
    [PublicAPI]
    public bool StartSunrisePresetVote() =>
        TryCreateSunrisePresetVote(null);

    /// <summary>
    /// Перезапускает цикл.
    /// </summary>
    [PublicAPI]
    public void ResetSunrisePresetVote() =>
        _presetVoteCycle.Reset();
}
