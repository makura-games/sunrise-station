using System.Linq;
using System.Threading;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.Surveys;
using Content.Shared.GameTicking;
using Robust.Shared.Player;
using Vars = Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars;

namespace Content.Server._Sunrise.Surveys;

public sealed partial class SurveySystem
{
    // Сборка каталога дорогая. Повторные открытия окна чаще этого срока получают один общий ответ.
    private static readonly TimeSpan CatalogDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CatalogTimeout = TimeSpan.FromSeconds(15);

    // Новый вход заменяет объект целиком. Поздний результат старого запроса теряет силу.
    private sealed class Visit(ICommonSession session, TimeSpan deadline, bool auto)
    {
        public readonly ICommonSession Session = session;
        public Guid Id => Session.UserId.UserId;
        public TimeSpan Deadline = deadline;
        public TimeSpan NextRequest;
        public TimeSpan NextCatalog;
        public TimeSpan NextLibrary;
        public TimeSpan NextPetitionList;
        public long HttpBefore;
        public TimeSpan Started;
        public TimeSpan NextSubmit;
        public bool Auto = auto;
        // Каталог нужен только для счётчика на кнопке: клиент его не запрашивал и окно не открывает.
        public bool Passive;
        public bool GhostReminder;
        public readonly HashSet<SurveySource> Sources = [];
        public readonly HashSet<SurveySource> Opened = [];
        public readonly Dictionary<Guid, SurveySource> Starts = [];
        public bool Waiting = true;
        public bool Checking;
        public bool Sending;
        public bool PetitionPending;
        public TimeSpan NextPetition;
        public SurveyPlayerState? State;
        public bool NeedState = true;
        public bool Failed;
        public int RequiredGeneration;
        public RequestSurveyLibraryEvent? Library;
        public int? PetitionPage;
        public readonly HashSet<SurveyVersion> Offered = [];
        public readonly HashSet<Guid> Completed = [];
        public readonly Dictionary<Guid, SurveySubmission> Retries = new();
    }

    private void OnJoinedLobby(PlayerJoinedLobbyEvent ev)
    {
        if (_api == null)
            return;

        // При входе на сервер окно автоматически не открываем — только показываем счётчик на кнопке.
        var session = ev.PlayerSession;
        var visit = new Visit(session, Now + CatalogTimeout, false)
        {
            Passive = true,
            Started = Now,
            HttpBefore = HttpRequests,
        };
        _visits[visit.Id] = visit;
        _nextBatch = TimeSpan.Zero;
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        FinishRound();
        _ghostChecks.Clear();
        _reminders.Clear();
        if (_api == null || !_cfg.GetCVar(Vars.SurveysAutoOpen))
            return;

        // Автооткрытие срабатывает при возвращении игроков в лобби после конца раунда.
        foreach (var session in _players.Sessions)
        {
            if (!InLobby(session))
                continue;

            var visit = new Visit(session, Now + CatalogTimeout, true)
            {
                Waiting = true,
                Started = Now,
                HttpBefore = HttpRequests,
            };
            _visits[visit.Id] = visit;
        }

        _nextBatch = TimeSpan.Zero;
    }

    private void OnRequest(RequestSurveysEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!CanUseSurveys(session))
            return;

        if (_api == null)
        {
            Send(new AvailableSurveysEvent([], false, SurveyResult.Unavailable), session);
            return;
        }

        var id = session.UserId.UserId;
        if (!_visits.TryGetValue(id, out var visit) || visit.Session != session)
            _visits[id] = visit = new Visit(session, Now, false);

        visit.HttpBefore = HttpRequests;
        visit.Started = Now;
        if (msg.Refresh)
        {
            if (visit.NextRequest > Now || visit.Sending || visit.PetitionPending)
            {
                Send(new AvailableSurveysEvent([], false, SurveyResult.RateLimited), session);
                return;
            }

            visit.NextRequest = Now + RequestSurveysEvent.RefreshDelay;
            visit.RequiredGeneration = _catalogGeneration + 1;
            RequestRefresh();
            if (!visit.Checking)
                Invalidate(visit);
        }

        visit.Auto = visit.Passive = visit.GhostReminder = false;
        visit.Waiting = true;
        visit.Deadline = Now + CatalogTimeout;
        Log.Debug("Surveys open: refresh={Refresh}, cached={Cached}", msg.Refresh, visit.State != null);
        Serve(visit);
    }

    private void Invalidate(Visit visit)
    {
        visit.State = null;
        visit.NeedState = true;
        visit.Failed = false;
        visit.Deadline = Now + CatalogTimeout;
        _nextBatch = TimeSpan.Zero;
    }

    private void OnLibrary(RequestSurveyLibraryEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!_visits.TryGetValue(session.UserId.UserId, out var visit) || visit.Session != session || !Current(visit))
            return;

        var before = HttpRequests;
        visit.Library = msg;
        Serve(visit);
        Log.Debug("Surveys history/report: HTTP delta={Requests}", HttpRequests - before);
    }

    private void Serve(Visit visit)
    {
        if (!visit.Waiting && visit.Library == null && visit.PetitionPage == null)
            return;

        // Игрок ещё ничего не запрашивал: загрузка ждёт своей очереди, отсчёт начнётся вместе с ней.
        if (visit.NeedState && (visit.Passive || visit.Auto))
            return;

        var expired = Now >= visit.Deadline;
        if ((visit.NeedState || visit.Checking || visit.RequiredGeneration > _catalogGeneration) && !expired)
            return;

        var state = visit.State;
        // Быстрые переходы объединяем, оставляя последний запрос игрока.
        if (visit.Library is { } msg && Now >= visit.NextLibrary)
        {
            visit.NextLibrary = Now + TimeSpan.FromMilliseconds(300);
            visit.Library = null;
            var library = state?.Libraries.GetValueOrDefault(msg.Locale == "en-US" ? "en-US" : "ru-RU");
            var result = msg.Id is { } id
                ? new SurveyLibraryEvent(null, library?.Reports.GetValueOrDefault(id))
                : new SurveyLibraryEvent(library?.Items, null);
            Send(result, visit.Session);
        }

        if (visit.PetitionPage is { } page && Now >= visit.NextPetitionList)
        {
            visit.NextPetitionList = Now + TimeSpan.FromMilliseconds(300);
            visit.PetitionPage = null;
            SendPetitions(visit, page);
        }

        if (!visit.Waiting || Now < visit.NextCatalog)
            return;

        if (visit.Failed || expired || !Fresh && !_refreshing && _failures > 0)
        {
            Deliver(visit, [], SurveyResult.Unavailable);
            return;
        }

        if (!Fresh || _catalog == null || state == null || !TrySeconds(visit.Session, out var seconds))
            return;

        var times = RoleTimes(visit.Session, _catalog.Forms);
        var round = RoundFor(visit.Session);
        var relevant = new HashSet<Guid>();
        if (round != null)
        {
            foreach (var form in _catalog.Forms)
            {
                if (round.Matches(visit.Id, form))
                    relevant.Add(form.Id);
            }
        }

        // Опросы по раунду игрока идут первыми: клиент показывает их отдельной группой в начале списка.
        var forms = _catalog.Forms.Where(f => !state.Completed.Contains(f.Id) && !visit.Completed.Contains(f.Id) &&
            MeetsPlaytime(f, seconds, times))
            .OrderByDescending(f => relevant.Contains(f.Id))
            .ThenByDescending(f => f.Priority)
            .ThenBy(f => f.ResponsesCount)
            .ThenBy(_ => Random.Shared.Next())
            .ToArray();
        Deliver(visit, forms, SurveyResult.Success, relevant);
    }

    internal static bool MeetsPlaytime(SurveyDefinition form, long seconds, IReadOnlyDictionary<string, long> times) =>
        seconds >= form.MinPlaytimeSeconds &&
        (form.MaxPlaytimeSeconds is null or 0 || seconds <= form.MaxPlaytimeSeconds) &&
        (form.RoleTracker == null || times.GetValueOrDefault(form.RoleTracker) >= form.MinRoleSeconds);

    private Dictionary<string, long> RoleTimes(ICommonSession session, IEnumerable<SurveyDefinition> forms)
    {
        var result = new Dictionary<string, long>();
        if (_playtime.TryGetTrackerTimes(session, out var times))
        {
            foreach (var form in forms)
            {
                if (form.RoleTracker is { } tracker && times.TryGetValue(tracker, out var time))
                    result[tracker] = Math.Max(0, (long) time.TotalSeconds);
            }
        }

        return result;
    }

    private void CheckVisits(SurveyApiClient client)
    {
        if (_visits.Count == 0)
            return;

        foreach (var visit in _visits.Values.ToArray())
        {
            if (!Current(visit))
            {
                _visits.Remove(visit.Id);
                continue;
            }

            Serve(visit);
            if (visit.Checking || _loads.Pending >= Capacity)
                continue;

            if (visit.NeedState)
            {
                visit.Checking = true;
                visit.NeedState = false;
                if (visit.Passive || visit.Auto)
                    visit.Deadline = Now + CatalogTimeout;
                Run(client, _loads, () => client.StateAsync(visit.Id), state =>
                {
                    // Место освободилось: следующего игрока берём сразу, не дожидаясь очередного обхода.
                    _nextBatch = TimeSpan.Zero;
                    if (!Current(visit))
                        return;

                    visit.Checking = false;
                    visit.State = state;
                    visit.Failed = state == null;
                    Serve(visit);
                });
            }
        }
    }

    private void Deliver(Visit visit, SurveyDefinition[] forms, SurveyResult result, HashSet<Guid>? relevant = null)
    {
        Log.Debug("Survey catalog delivered: auto={Auto}, passive={Passive}, elapsed={Elapsed} ms, server HTTP delta={Requests}",
            visit.Auto, visit.Passive, (Now - visit.Started).TotalMilliseconds, HttpRequests - visit.HttpBefore);
        var passive = visit.Passive;
        visit.Waiting = visit.Passive = false;
        if (!passive)
            visit.NextCatalog = Now + CatalogDelay;
        if (result == SurveyResult.Success)
        {
            visit.Offered.Clear();
            foreach (var id in visit.Retries.Keys.ToArray())
            {
                if (!forms.Any(f => f.Id == id && f.Revision == visit.Retries[id].Revision))
                    visit.Retries.Remove(id);
            }

            foreach (var form in forms)
            {
                visit.Offered.Add(new SurveyVersion(form.Id, form.Revision));
            }
        }

        var ids = forms.Where(f => relevant?.Contains(f.Id) == true).Select(f => f.Id).ToArray();
        var reminder = visit.GhostReminder && IsGhost(visit.Session) &&
            _cfg.GetCVar(Vars.SurveysGhostReminder);
        visit.GhostReminder = false;
        if (forms.Length > 0)
        {
            Offer(visit, SurveySource.Button);
            if (reminder)
            {
                GhostReminded(visit.Id);
                Offer(visit, SurveySource.Ghost);
            }
            if (visit.Auto && _cfg.GetCVar(Vars.SurveysAutoOpen))
                Offer(visit, SurveySource.PostRound);
        }
        if (passive)
        {
            if (result != SurveyResult.Success && IsGhost(visit.Session))
            {
                var retry = Now + TimeSpan.FromMinutes(1);
                _ghostChecks.TryAdd(visit.Id, (retry, retry));
            }

            // Счётчику нужен только успешный каталог. Петиции клиент получит, когда откроет окно.
            if (result == SurveyResult.Success)
                Send(new AvailableSurveysEvent(forms, false, result) { Relevant = ids, Passive = true, GhostReminder = reminder }, visit.Session);
            return;
        }

        if (!visit.Auto || forms.Length > 0 && _cfg.GetCVar(Vars.SurveysAutoOpen))
        {
            Send(new AvailableSurveysEvent(forms, visit.Auto, result)
            {
                Relevant = ids,
                Petitions = result == SurveyResult.Success ? BuildPetitionPage(visit, 0) : null,
            }, visit.Session);
        }
    }
}
