using System.Linq;
using Content.Shared._Sunrise.Surveys;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Surveys;

public sealed partial class SurveySystem
{
    private void OnSubmit(SubmitSurveyEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!_visits.TryGetValue(session.UserId.UserId, out var visit) || visit.Session != session || !Current(visit))
            return;

        void Reply(SurveyResult result, string[]? fields = null)
        {
            Send(new SurveySubmissionResultEvent(msg.SurveyId, result, fields ?? []), session);
        }

        if (visit.Sending)
            return;
        if (visit.NextSubmit > Now || visit.Waiting || _actions.Pending >= Capacity)
        {
            Reply(SurveyResult.RateLimited);
            return;
        }

        visit.NextSubmit = Now + TimeSpan.FromSeconds(1);
        if (_api is not { } client || !Fresh || !TrySeconds(session, out var seconds))
        {
            Reply(SurveyResult.Unavailable);
            return;
        }

        if (visit.Completed.Contains(msg.SurveyId))
        {
            Reply(SurveyResult.AlreadySubmitted);
            return;
        }

        var form = _catalog!.Forms.FirstOrDefault(f => f.Id == msg.SurveyId);
        if (form == null)
        {
            Reply(SurveyResult.Closed);
            return;
        }

        if (form.Revision != msg.Revision || !visit.Offered.Contains(new SurveyVersion(form.Id, form.Revision)))
        {
            Reply(SurveyResult.RevisionMismatch);
            return;
        }

        var times = RoleTimes(session, [form]);
        if (!MeetsPlaytime(form, seconds, times))
        {
            Reply(SurveyResult.InsufficientPlaytime);
            return;
        }

        if (!SurveyValidator.Validate(form, msg.Answers, out var fields))
        {
            Reply(SurveyResult.Invalid, fields);
            return;
        }

        var values = SurveyMapper.Answers(form, msg.Answers);
        // API сравнивает хеш всего запроса. При повторе сохраняем время и раунд первой попытки.
        if (!visit.Retries.TryGetValue(form.Id, out var submission) || submission.Revision != form.Revision ||
            !SameAnswers(submission.Answers, values))
        {
            var account = new SurveyAccount(visit.Id, seconds, session.Name)
            {
                Trackers = times,
            };
            submission = new SurveySubmission(Guid.NewGuid(), form.Revision, account, _server,
                _ticker.RoundId == 0 ? null : _ticker.RoundId, values);
            visit.Retries[form.Id] = submission;
        }

        var source = visit.Starts.GetValueOrDefault(form.Id, SurveySource.Button);
        visit.Sending = true;
        Run(client, _actions, () => client.SubmitAsync(form.Id, submission), receipt =>
        {
            if (receipt?.Result == SurveyResult.Success)
            {
                Count(source, "submitted");
                StopGhostReminders(visit.Id);
            }
            if (!Current(visit))
                return;

            visit.Sending = false;
            var result = receipt?.Result ?? SurveyResult.Unavailable;
            if (result is SurveyResult.Success or SurveyResult.AlreadySubmitted)
            {
                visit.Completed.Add(form.Id);
                Invalidate(visit);
            }
            if (result is SurveyResult.RevisionMismatch or SurveyResult.Closed)
                RequestRefresh();
            if (result is not (SurveyResult.Unavailable or SurveyResult.RateLimited))
                visit.Retries.Remove(form.Id);

            Reply(result, receipt?.Fields);
        });
    }

    private static bool SameAnswers(Dictionary<string, object> original, Dictionary<string, object> current)
    {
        return original.Count == current.Count && original.All(pair =>
            current.TryGetValue(pair.Key, out var value) &&
            (pair.Value is string[] keys && value is string[] other ? keys.SequenceEqual(other) : Equals(pair.Value, value)));
    }
}
