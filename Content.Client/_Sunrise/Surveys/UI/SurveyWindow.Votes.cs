using System.Linq;
using Content.Client.Administration.UI.CustomControls;
using Content.Client.Stylesheets.Palette;
using Robust.Shared.Utility;
using Content.Shared._Sunrise.Surveys;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Surveys.UI;

public sealed partial class SurveyWindow
{
    private readonly List<VoteCard> _votes = [];
    private VoteCard? _pendingVote;

    private void TryVote(VoteCard card)
    {
        if (_busy || !_votes.Contains(card) || !card.CanVote)
            return;

        _pendingVote = card;
        SetBusy(true);
        var form = card.Form;
        Submitted?.Invoke(new SubmitSurveyEvent(form.Definition.Id, form.Definition.Revision, form.Answers()));
    }

    private sealed class VoteCard : BoxContainer
    {
        private readonly SurveyWindow _window;
        private readonly SurveyQuestionControl _question;
        private readonly Button _submit = new() { MinWidth = 160, MinHeight = 40 };
        private readonly RichTextLabel _status = new() { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
        private bool _started;
        public readonly SurveyFormState Form;
        public bool CanVote => !_submit.Disabled;

        public VoteCard(SurveyWindow window, SurveyFormState form)
        {
            _window = window;
            Form = form;
            Orientation = LayoutOrientation.Vertical;
            SeparationOverride = 14;
            var definition = form.Definition;
            var title = new RichTextLabel { HorizontalExpand = true };
            var escaped = SurveyQuestionControl.HeadingMarkup(TitleOf(definition));
            title.SetMessage(FormattedMessage.FromMarkupOrThrow($"[font size=20][bold][color={Palettes.Gold.Text.ToHex()}]{escaped}[/color][/bold][/font]"));
            AddChild(title);
            if (definition.ResponsesCount >= MinimumVisibleResponses)
                AddChild(SurveyQuestionControl.Plain(Loc.GetString("sunrise-surveys-responses-count",
                    ("count", definition.ResponsesCount)), true));
            AddDescription(this, definition);
            AddChild(new HSeparator());

            _question = new SurveyQuestionControl(definition.Questions.Single(), form, OnChoiceChanged, inlineVote: true);
            AddChild(_question);

            AddChild(new HSeparator());
            var footer = new CardHeader { SeparationOverride = CardHeader.Gap };
            footer.AddChild(_status);
            _submit.Text = Loc.GetString("sunrise-surveys-vote");
            _submit.OnPressed += _ => window.TryVote(this);
            footer.AddChild(_submit);
            AddChild(footer);
            SetHint();
            SetBusy(false);
        }

        private void SetHint()
        {
            _status.SetMessage(Loc.GetString("sunrise-surveys-vote-privacy"));
            _status.Modulate = Color.FromHex("#CBCBD2");
        }

        private void OnChoiceChanged()
        {
            // Прокрутка списка не означает, что игрок начал голосовать.
            if (!_started)
            {
                _started = true;
                _window.FormStarted?.Invoke(Form.Definition.Id);
            }

            SetHint();
            SetBusy(_window._busy);
        }

        public void SetBusy(bool busy)
        {
            _question.Refresh(true, true, busy);
            _question.ShowError(false);
            _submit.Disabled = busy || !SurveyValidator.Validate(Form.Definition, Form.Answers(), out _);
            if (_window._pendingVote == this)
                _status.SetMessage(Loc.GetString("sunrise-surveys-vote-sending"));
        }

        public void ShowResult(SurveySubmissionResultEvent receipt, bool finished)
        {
            var message = ResultMessage(receipt.Result, true);
            if (finished)
            {
                // Оставляем подтверждение на месте голосования до обновления списка.
                RemoveAllChildren();
                AddChild(SurveyQuestionControl.Strong(TitleOf(Form.Definition)));
                AddChild(SurveyQuestionControl.Plain(message));
                return;
            }

            _status.Modulate = Color.FromHex("#FF968A");
            _status.SetMessage(message);
            _question.ShowError(receipt.Fields.Contains(Form.Definition.Questions.Single().Key));
        }
    }
}
