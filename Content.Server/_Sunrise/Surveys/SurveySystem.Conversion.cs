using System.Linq;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.Surveys;
using Content.Shared.Mobs;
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

    private readonly HashSet<Guid> _deaths = [];
    private static readonly TimeSpan GhostReminderDelay = TimeSpan.FromSeconds(30);
    private readonly Dictionary<Guid, (TimeSpan CheckAt, TimeSpan ReminderAt)> _ghostChecks = [];
    private readonly HashSet<Guid> _reminded = [];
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

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (_api == null || args.NewMobState != MobState.Dead && args.OldMobState != MobState.Dead ||
            !_minds.TryGetMind(args.Target, out _, out var mind) || mind.UserId is not { } user)
            return;

        if (args.NewMobState == MobState.Dead)
            _deaths.Add(user.UserId);
        else
            _deaths.Remove(user.UserId);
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

            var eligible = _deaths.Contains(id) && !_reminded.Contains(id) && _cfg.GetCVar(Vars.SurveysGhostReminder);
            if (eligible && Now < due.ReminderAt)
                _ghostChecks[id] = (due.ReminderAt, due.ReminderAt);
            else
                _ghostChecks.Remove(id);

            visit.Started = Now;
            visit.Deadline = Now + TimeSpan.FromSeconds(15);
            visit.HttpBefore = HttpRequests;
            visit.Auto = false;
            visit.NeedState = visit.State == null || visit.Failed;
            visit.Failed = false;
            visit.Waiting = visit.Passive = true;
            visit.GhostReminder = eligible && visit.Started >= due.ReminderAt;
        }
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
