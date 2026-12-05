using Content.Server.Antag;
using Content.Shared.GameTicking;
using Content.Sunrise.Interfaces.Shared;
using Prometheus;
using Robust.Shared.Network;

namespace Content.Server._Sunrise.GameplayMetrics;

/// <summary>
/// Метрики доступа к антагонистам: спрос на старте раунда и фактические назначения
/// с разбивкой на бесплатных игроков, подписчиков и подписчиков с гарантом на этого антагониста.
/// </summary>
public sealed partial class MetricsSystem
{
    private const string AntagClassGuarantee = "guarantee";
    private const string AntagClassSponsor = "sponsor";
    private const string AntagClassFree = "free";

    private static readonly Counter AntagCandidatesTotal = Metrics.CreateCounter(
        "ss14_antag_candidates_total",
        "Ready players allowed to and wishing to play each antagonist at round start, by player class.",
        new CounterConfiguration { LabelNames = ["antag", "player_class"] });

    private static readonly Counter AntagAssignedTotal = Metrics.CreateCounter(
        "ss14_antag_assigned_total",
        "Players assigned as an antagonist by antag selection, by antagonist and player class.",
        new CounterConfiguration { LabelNames = ["antag", "player_class"] });

    private ISharedSponsorsManager? _sponsors;

    private void InitializeAntag()
    {
        // Менеджер подписок есть только в сборке с приватной частью.
        IoCManager.Instance!.TryResolveType(out _sponsors);
    }

    /// <summary>
    /// Считает спрос: каждого готового игрока по каждому антагонисту, на которого он допущен и которого отметил.
    /// </summary>
    private void RecordAntagDemand()
    {
        foreach (var session in _player.Sessions)
        {
            if (_gameTicker.LobbyEnabled &&
                (!_gameTicker.PlayerGameStatuses.TryGetValue(session.UserId, out var status) ||
                 status != PlayerGameStatus.ReadyToPlay))
                continue;

            foreach (var antag in _antagSelection.GetValidAntagPreferences(session))
            {
                AntagCandidatesTotal.WithLabels(antag.Id, GetAntagPlayerClass(session.UserId, [antag.Id])).Inc();
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnAntagSelected(ref AfterAntagEntitySelectedEvent args)
    {
        if (args.Session is not { } session)
            return;

        var roles = new List<string>(args.Def.PrefRoles.Count + args.Def.FallbackRoles.Count);
        foreach (var role in args.Def.PrefRoles)
        {
            roles.Add(role.Id);
        }

        foreach (var role in args.Def.FallbackRoles)
        {
            roles.Add(role.Id);
        }

        // Метка совпадает с меткой спроса, если у описания антагониста есть основная роль.
        var antag = roles.Count > 0 ? roles[0] : args.Def.ID;
        AntagAssignedTotal.WithLabels(antag, GetAntagPlayerClass(session.UserId, roles)).Inc();
    }

    private string GetAntagPlayerClass(NetUserId userId, List<string> antagRoles)
    {
        if (_sponsors == null)
            return AntagClassFree;

        if (_sponsors.TryGetPriorityAntags(userId, out var priorities))
        {
            foreach (var role in antagRoles)
            {
                if (priorities.Contains(role))
                    return AntagClassGuarantee;
            }
        }

        return _sponsors.IsSponsor(userId) ? AntagClassSponsor : AntagClassFree;
    }
}
