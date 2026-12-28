using System.Linq;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.Surveys;
using Content.Shared.Ghost.Components;
using Robust.Shared.Player;
using Prometheus;
using Vars = Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars;

namespace Content.Server._Sunrise.Surveys;

public sealed partial class SurveySystem
{
    internal static readonly Counter Conversion = Metrics.CreateCounter(
        "ss14_survey_events_total",
        "Survey offers and opens per visit, starts per form and accepted submissions.",
        new CounterConfiguration { LabelNames = ["source", "step"] });

    private const int MaxGhostReminders = 2;
    private static readonly TimeSpan GhostReminderDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Пауза перед повторным приглашением призраку, который после первого не прошёл ни одного опроса.
    /// </summary>
    internal TimeSpan GhostReminderRepeat = TimeSpan.FromMinutes(10);

    private readonly Dictionary<Guid, (TimeSpan CheckAt, TimeSpan ReminderAt)> _ghostChecks = [];
    // Сколько приглашений призрак получил за раунд и когда можно показать следующее.
    private readonly Dictionary<Guid, (int Count, TimeSpan NextAt)> _reminders = [];
    private TimeSpan _nextReminderCheck;

    private void OnSurveyPlayerAttached(PlayerAttachedEvent args)
    {
        if (_api == null)
            return;

        var id = args.Player.UserId.UserId;
        if (_visits.TryGetValue(id, out var visit))
            visit.GhostReminder = false;

        if (HasComp<GhostComponent>(args.Entity))
        {
            // Счётчик доступен сразу после загрузки панели. Приглашение ждёт, пока игрок решает, вернуться ли в тело.
            var now = Now;
            _ghostChecks[id] = (now + TimeSpan.FromSeconds(2), now + GhostReminderDelay);
        }
        else
            _ghostChecks.Remove(id);
    }

    private void CheckReminders()
    {
        if (_api == null || _ghostChecks.Count == 0 || Now < _nextReminderCheck || _ticker.RunLevel != GameRunLevel.InRound)
            return;

        _nextReminderCheck = Now + TimeSpan.FromSeconds(1);
        foreach (var session in _players.Sessions)
        {
            var id = session.UserId.UserId;
            if (!_ghostChecks.TryGetValue(id, out var due) || Now < due.CheckAt)
                continue;

            if (!IsGhost(session))
            {
                _ghostChecks.Remove(id);
                continue;
            }

            if (!_visits.TryGetValue(id, out var visit) || visit.Session != session)
                _visits[id] = visit = new Visit(session, Now, false);
            else if (visit.Waiting || visit.Sending || visit.Checking)
                continue;

            var (count, nextAt) = _reminders.GetValueOrDefault(id);
            var remindAt = due.ReminderAt > nextAt ? due.ReminderAt : nextAt;
            var eligible = count < MaxGhostReminders && _cfg.GetCVar(Vars.SurveysGhostReminder);
            if (eligible && Now < remindAt)
                _ghostChecks[id] = (remindAt, remindAt);
            else
                _ghostChecks.Remove(id);

            visit.Started = Now;
            visit.Deadline = Now + TimeSpan.FromSeconds(15);
            visit.HttpBefore = HttpRequests;
            visit.Auto = false;
            visit.NeedState = visit.State == null || visit.Failed;
            visit.Failed = false;
            visit.Waiting = visit.Passive = true;
            visit.GhostReminder = eligible && visit.Started >= remindAt;
        }
    }

    private void GhostReminded(Guid id)
    {
        var count = _reminders.GetValueOrDefault(id).Count + 1;
        var nextAt = Now + GhostReminderRepeat;
        _reminders[id] = (count, nextAt);
        if (count < MaxGhostReminders)
            _ghostChecks[id] = (nextAt, nextAt);
    }

    // Игрок уже откликнулся на приглашение: повторять его в этом раунде незачем.
    private void StopGhostReminders(Guid id)
    {
        if (_reminders.ContainsKey(id))
            _reminders[id] = (MaxGhostReminders, TimeSpan.Zero);
    }

    private static void Count(SurveySource source, string step)
    {
        var label = source switch
        {
            SurveySource.PostRound => "post_round",
            SurveySource.Ghost => "ghost",
            _ => "button",
        };
        Conversion.WithLabels(label, step).Inc();
    }

    private static void Offer(Visit visit, SurveySource source)
    {
        if (visit.Sources.Add(source))
            Count(source, "offered");
    }

    private void OnInteraction(SurveyInteractionEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!_visits.TryGetValue(session.UserId.UserId, out var visit) || visit.Session != session ||
            !Current(visit) || !visit.Sources.Contains(msg.Source))
            return;

        if (msg.Started is not { } id)
        {
            if (visit.Opened.Add(msg.Source))
                Count(msg.Source, "opened");
            return;
        }

        if (!visit.Opened.Contains(msg.Source) || visit.Completed.Contains(id) ||
            !visit.Offered.Any(version => version.SurveyId == id))
            return;

        if (visit.Starts.TryAdd(id, msg.Source))
            Count(msg.Source, "started");
    }
}
