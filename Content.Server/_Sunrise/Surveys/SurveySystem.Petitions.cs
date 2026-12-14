using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Shared._Sunrise.Surveys;
using Robust.Shared.Network;

namespace Content.Server._Sunrise.Surveys;

public sealed partial class SurveySystem
{
    [Dependency] private IPlayerLocator _locator = default!;
    private readonly Dictionary<Guid, string> _authorNames = new();
    private bool _loadingAuthors;

    // Имена загружаются вместе с каталогом, независимо от открытия вкладки.
    private async Task LoadAuthors(SurveyCatalog catalog)
    {
        _loadingAuthors = true;
        try
        {
            var authors = catalog.PetitionAuthors.Values.ToHashSet();
            foreach (var stale in _authorNames.Keys.Where(id => !authors.Contains(id)).ToArray())
            {
                _authorNames.Remove(stale);
            }

            foreach (var id in authors)
            {
                if (_authorNames.ContainsKey(id))
                    continue;

                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    var player = await _locator.LookupIdAsync(new NetUserId(id), timeout.Token);
                    if (_catalog?.PetitionAuthors != catalog.PetitionAuthors)
                        return;

                    if (player != null)
                        _authorNames[id] = player.Username;
                }
                catch (Exception e)
                {
                    Log.Debug("Petition author lookup failed: {0}", e.GetType().Name);
                }
            }
        }
        finally
        {
            _loadingAuthors = false;
        }
    }

    private string? AuthorName(SurveyCatalog catalog, Guid petition)
    {
        if (!catalog.PetitionAuthors.TryGetValue(petition, out var author))
            return null;

        return _players.TryGetSessionById(new NetUserId(author), out var session)
            ? session.Name
            : _authorNames.GetValueOrDefault(author, "");
    }

    private void OnPetition(PetitionRequestEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!_visits.TryGetValue(session.UserId.UserId, out var visit) || visit.Session != session || !Current(visit))
            return;

        if (msg.Action == PetitionAction.List && ValidPetition(msg))
        {
            var before = HttpRequests;
            visit.PetitionPage = msg.Page;
            Serve(visit);
            Log.Debug("Surveys petitions: HTTP delta={Requests}", HttpRequests - before);
            return;
        }

        if (visit.PetitionPending || visit.Sending || visit.NextPetition > Now + TimeSpan.FromMilliseconds(600) || _pending >= Capacity)
        {
            RaiseNetworkEvent(new PetitionResponseEvent(SurveyResult.RateLimited), session);
            return;
        }

        // Разрешаем три быстрых действия подряд, затем восстанавливаем по одному каждые 300 мс.
        visit.NextPetition = (visit.NextPetition > Now ? visit.NextPetition : Now) + TimeSpan.FromMilliseconds(300);
        if (!ValidPetition(msg))
        {
            RaiseNetworkEvent(new PetitionResponseEvent(SurveyResult.Invalid), session);
            return;
        }

        if (_api is not { } client || visit.State is not { } state || !TrySeconds(session, out var seconds))
        {
            RaiseNetworkEvent(new PetitionResponseEvent(SurveyResult.Unavailable), session);
            return;
        }

        visit.PetitionPending = true;
        Run(client, () => client.ChangePetitionAsync(visit.Id, seconds, msg), response =>
        {
            if (!Current(visit))
                return;

            visit.PetitionPending = false;
            if (response is not { Result: SurveyResult.Success })
            {
                RaiseNetworkEvent(new PetitionResponseEvent(response?.Result ?? SurveyResult.Unavailable), session);
                return;
            }

            if (msg.Action == PetitionAction.Propose)
            {
                var proposal = new PetitionProposal(response.Id, msg.Title, msg.Description, "pending",
                    DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), 0, 0);
                visit.State = state with { Pending = true, Proposals = [proposal, .. state.Proposals] };
            }
            else
            {
                if (msg.Action == PetitionAction.Sign)
                    state.Signed.Add(msg.Id);
                else
                    state.Signed.Remove(msg.Id);

                if (_catalog is { } catalog)
                {
                    _catalog = catalog with
                    {
                        ETag = null,
                        Petitions = catalog.Petitions.Select(p => p.Id == msg.Id
                            ? p with { Signatures = response.Signatures } : p).ToArray(),
                    };
                }
            }

            SendPetitions(visit, msg.Page);
        });
    }

    private void SendPetitions(Visit visit, int page)
    {
        var data = BuildPetitionPage(visit, page);
        RaiseNetworkEvent(new PetitionResponseEvent(data == null ? SurveyResult.Unavailable : SurveyResult.Success, data), visit.Session);
    }

    private PetitionPage? BuildPetitionPage(Visit visit, int page)
    {
        if (visit.State is not { } state || !Fresh || _catalog == null || !TrySeconds(visit.Session, out var seconds))
            return null;

        const int size = PetitionPage.Size;
        var items = _catalog.Petitions.Skip(page * size).Take(size).Select(p => p with
        {
            Author = AuthorName(_catalog, p.Id),
            Signed = state.Signed.Contains(p.Id),
            Eligible = seconds >= p.MinPlaytimeSeconds,
        }).ToArray();
        return new PetitionPage(items, (page + 1) * size < _catalog.Petitions.Length, state.Pending)
        {
            Total = _catalog.Petitions.Length,
            OwnTotal = state.Proposals.Length,
            Proposals = state.Proposals.Skip(page * size).Take(size).Select(proposal =>
                _catalog.Petitions.FirstOrDefault(p => p.Id == proposal.Id) is { } active
                    ? proposal with { Signatures = active.Signatures, Goal = active.Goal, State = active.Paused ? "paused" : "active" }
                    : proposal).ToArray(),
        };
    }

    private static bool ValidPetition(PetitionRequestEvent msg)
    {
        if (msg.Page is < 0 or > 1000000)
            return false;

        if (msg.Action == PetitionAction.Propose)
        {
            return msg.Id == Guid.Empty && msg.Title is { Length: > 0 and <= 240 } &&
                   msg.Description is { Length: > 0 and <= 3000 } &&
                   !string.IsNullOrWhiteSpace(msg.Title) && !string.IsNullOrWhiteSpace(msg.Description);
        }

        return msg.Title == "" && msg.Description == "" && msg.Action switch
        {
            PetitionAction.List => msg.Id == Guid.Empty,
            PetitionAction.Sign or PetitionAction.Withdraw => msg.Id != Guid.Empty,
            _ => false,
        };
    }
}
