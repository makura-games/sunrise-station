using Content.Server.Antag;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Content.Sunrise.Interfaces.Shared;
using Prometheus;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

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
    /// Снимает спрос: каждого готового игрока по каждому антагонисту, на которого он допущен и которого отметил.
    /// Публикуется вместе с остальным снимком старта, только если раунд запустился.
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
                _roundStartSnapshot.Add(new RoundStartSample(
                    AntagCandidatesTotal,
                    antag.Id,
                    GetAntagPlayerClass(session.UserId, antag.Id)));
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnAntagSelected(ref AfterAntagEntitySelectedEvent args)
    {
        if (args.Session is not { } session)
            return;

        // Метка и класс берутся по той же роли, что и в спросе: по отмеченной игроком роли этого антагониста.
        var preferences = new HashSet<ProtoId<AntagPrototype>>(_antagSelection.GetValidAntagPreferences(session));
        var antag = FindPreferredRole(args.Def.PrefRoles, preferences) ??
                    FindPreferredRole(args.Def.FallbackRoles, preferences) ??
                    (args.Def.PrefRoles.Count > 0 ? args.Def.PrefRoles[0].Id : args.Def.ID);

        AntagAssignedTotal.WithLabels(antag, GetAntagPlayerClass(session.UserId, antag)).Inc();
    }

    private static string? FindPreferredRole(
        List<ProtoId<AntagPrototype>> roles,
        HashSet<ProtoId<AntagPrototype>> preferences)
    {
        foreach (var role in roles)
        {
            if (preferences.Contains(role))
                return role.Id;
        }

        return null;
    }

    private string GetAntagPlayerClass(NetUserId userId, string antag)
    {
        if (_sponsors == null)
            return AntagClassFree;

        if (_sponsors.TryGetPriorityAntags(userId, out var priorities) && priorities.Contains(antag))
            return AntagClassGuarantee;

        return _sponsors.IsSponsor(userId) ? AntagClassSponsor : AntagClassFree;
    }
}
