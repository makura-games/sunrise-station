using Content.Shared.Tips;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Client.Tips;

public sealed partial class TippyUIController
{
    private sealed record Reminder(TippyEvent Message, Func<bool> Available, Action Open);
    private Reminder? _surveyReminder;

    internal void ShowSurveyReminder(Func<bool> available, Action open)
    {
        var message = new TippyEvent(Loc.GetString("sunrise-surveys-ghost-tip"), "Tippy", 15f, 3f, 0.5f);
        _surveyReminder = new Reminder(message, available, open);
    }

    private void UpdateSurveyReminder(TippyUI tippy)
    {
        if (_surveyReminder is not { } reminder)
            return;

        if (!reminder.Available())
        {
            if (_currentMessage == reminder.Message)
            {
                SetSurveyClick(tippy, null);
                tippy.State = TippyUI.TippyState.Hiding;
                _secondsUntilNextState = 0;
            }
            _surveyReminder = null;
            return;
        }

        // Ждём окончания обычных подсказок, чтобы устаревшее приглашение не попало в очередь.
        if (tippy.State == TippyUI.TippyState.Hidden && _queuedMessages.Count == 0)
        {
            _queuedMessages.Enqueue(reminder.Message);
            _secondsUntilNextState = 0;
        }
    }

    private void SetSurveyClick(TippyUI tippy, TippyEvent? message)
    {
        if (_surveyReminder is not { } reminder)
            return;

        if (message == reminder.Message)
        {
            tippy.MouseFilter = Control.MouseFilterMode.Stop;
            tippy.OnKeyBindDown += OnSurveyClick;
        }
        else if (_currentMessage == reminder.Message)
        {
            tippy.OnKeyBindDown -= OnSurveyClick;
            tippy.MouseFilter = Control.MouseFilterMode.Ignore;
            _surveyReminder = null;
        }
    }

    private void OnSurveyClick(GUIBoundKeyEventArgs args)
    {
        if (args.Function != EngineKeyFunctions.UIClick || _surveyReminder is not { } reminder || !reminder.Available())
            return;

        args.Handle();
        reminder.Open();
    }
}
