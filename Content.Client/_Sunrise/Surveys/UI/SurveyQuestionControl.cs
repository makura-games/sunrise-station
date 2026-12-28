using System.Linq;
using System.Text.RegularExpressions;
using Content.Client.Stylesheets;
using Content.Shared._Sunrise.Surveys;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Surveys.UI;

public sealed class SurveyQuestionControl : BoxContainer
{
    private readonly SurveyQuestion _question;
    private readonly RichTextLabel? _selectionCount;
    private readonly SurveyFormState _state;
    private readonly Action _changed;
    private readonly Dictionary<string, BaseButton> _options = new();
    private readonly Label _error = new() { Visible = false, Modulate = Color.FromHex("#FF968A") };
    private readonly TextEdit? _input;
    private readonly Label? _counter;

    public SurveyQuestionControl(SurveyQuestion question, SurveyFormState state, Action changed, bool inlineVote = false)
    {
        _question = question;
        _state = state;
        _changed = changed;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = inlineVote ? 10 : 12;
        var label = SurveyWindow.Translate(question.Translations, question.Label);
        if (!inlineVote || label != SurveyWindow.Translate(state.Definition.Translations, state.Definition.Title))
            AddChild(Strong(label + (question.Required && !inlineVote ? " *" : "")));
        var hint = SurveyWindow.Translate(question.Translations, question.Hint, true);
        if (!string.IsNullOrWhiteSpace(hint))
            AddChild(Plain(hint, true));

        if (question.Type == SurveyQuestionType.Text)
        {
            _input = new TextEdit { SetHeight = 82, TextRope = new Rope.Leaf(state.Values(question.Key).FirstOrDefault() ?? "") };
            _counter = new Label { HorizontalAlignment = HAlignment.Right };
            _input.OnTextChanged += _ => TextChanged();
            AddChild(SurveyWindow.Card(_input, true));
            AddChild(_counter);
            CountText();
        }
        else
        {
            if (inlineVote && question.Type == SurveyQuestionType.MultiChoice)
            {
                _selectionCount = Plain("", true);
                AddChild(_selectionCount);
            }
            BuildChoices(inlineVote);
        }

        _error.Text = Loc.GetString("sunrise-surveys-invalid-field");
        AddChild(_error);
    }

    // Внешний текст не должен интерпретироваться как разметка игрового чата.
    public static RichTextLabel Plain(string text, bool muted = false)
    {
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(text);
        if (muted)
            label.Modulate = Color.FromHex("#CBCBD2");
        return label;
    }

    // В жирном начертании нет пиктограмм. Для них используем игровой шрифт Emoji
    // без селектора цветного варианта, который иначе рисуется отдельным символом.
    private static readonly Regex EmojiPattern = new(@"([\uD83C-\uD83E][\uDC00-\uDFFF])\uFE0F?");

    internal static string HeadingMarkup(string text) =>
        EmojiPattern.Replace(FormattedMessage.EscapeText(text), "[font=\"Emoji\"]$1[/font]");

    internal static RichTextLabel Strong(string text)
    {
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(FormattedMessage.FromMarkupOrThrow($"[color=white][bold]{HeadingMarkup(text)}[/bold][/color]"));
        return label;
    }

    private void BuildChoices(bool inlineVote)
    {
        var multi = _question.Type == SurveyQuestionType.MultiChoice;
        var horizontal = _question.Type is SurveyQuestionType.Scale or SurveyQuestionType.Bool;
        var group = multi ? null : new ButtonGroup();
        // Шкала учитывает полную ширину подписей и переносит кнопки, которые не помещаются в строку.
        Container choices;
        if (_question.Type == SurveyQuestionType.Scale)
            choices = new WrapContainer
            {
                SeparationOverride = 7,
                CrossSeparationOverride = 7,
                HorizontalExpand = true,
            };
        else if (inlineVote && !horizontal && _question.Options.Length >= 4 &&
                 _question.Options.All(o => SurveyWindow.Translate(o.Translations, o.Label).Length <= 20))
            choices = new GridContainer { Columns = 2, HSeparationOverride = 10, VSeparationOverride = 8 };
        else
            choices = new BoxContainer
            {
                Orientation = horizontal ? LayoutOrientation.Horizontal : LayoutOrientation.Vertical,
                SeparationOverride = 7,
            };
        if (multi && !inlineVote)
        {
            AddChild(Plain(Loc.GetString("sunrise-surveys-range",
                ("min", _question.Required ? _question.MinSelections : 0),
                ("max", _question.MaxSelections)), true));
        }

        AddChild(choices);
        if (_question.Type == SurveyQuestionType.Bool)
        {
            AddOption("true", Loc.GetString("sunrise-surveys-yes"));
            AddOption("false", Loc.GetString("sunrise-surveys-no"));
            return;
        }

        foreach (var option in _question.Options)
        {
            AddOption(option.Key, SurveyWindow.Translate(option.Translations, option.Label));
        }

        void AddOption(string key, string label)
        {
            BaseButton button;
            if (horizontal || inlineVote)
            {
                button = new Button { Text = label, ToolTip = label, MinHeight = 48, ClipText = inlineVote && !horizontal };
            }
            else
            {
                // При ClipText минимальная ширина подписи равна нулю. Отдаём ей место рядом с флажком.
                var check = new CheckBox { MinHeight = 36, Text = label, ClipText = true, ToolTip = label };
                check.Label.HorizontalExpand = true;
                button = check;
            }

            button.HorizontalExpand = true;
            button.ToggleMode = true;
            if (group != null)
                button.Group = group;
            _options.Add(key, button);
            choices.AddChild(button);
            button.OnPressed += _ =>
            {
                var values = _options.Where(pair => pair.Value.Pressed).Select(pair => pair.Key).ToArray();
                _state.Set(_question.Key, values);
                _changed();
            };
        }
    }

    private string CountText() => CountText(_input!, _counter!, _question.MaxLength);

    internal static string CountText(TextEdit input, Label counter, int maximum)
    {
        var text = Rope.Collapse(input.TextRope);
        var length = 0;
        var end = 0;
        while (end < text.Length && length < maximum)
        {
            end += char.IsSurrogatePair(text, end) ? 2 : 1;
            length++;
        }

        if (end < text.Length)
        {
            text = text[..end];
            input.TextRope = new Rope.Leaf(text);
            input.CursorPosition = input.SelectionStart = new TextEdit.CursorPos(end, default);
        }

        counter.Text = Loc.GetString("sunrise-surveys-count", ("count", length), ("max", maximum));
        return text;
    }

    private void TextChanged()
    {
        var text = CountText();
        _state.Set(_question.Key, string.IsNullOrWhiteSpace(text) ? [] : [text]);
        _changed();
    }

    public void ShowError(bool error) => _error.Visible = error;

    public void Refresh(bool visible, bool enabled, bool sending)
    {
        Visible = visible;
        Modulate = enabled ? Color.White : Color.FromHex("#959595");
        var selected = _state.Values(_question.Key);
        if (_selectionCount != null)
            _selectionCount.SetMessage(Loc.GetString("sunrise-surveys-vote-count",
                ("count", selected.Length), ("min", _question.MinSelections), ("max", _question.MaxSelections)));

        foreach (var (key, button) in _options)
        {
            button.Pressed = selected.Contains(key);
            if (_state.Definition.Kind == "community")
            {
                if (button.Pressed)
                    button.AddStyleClass(StyleClass.Positive);
                else
                    button.RemoveStyleClass(StyleClass.Positive);
            }
            button.Disabled = sending || !enabled ||
                (_question.Type == SurveyQuestionType.MultiChoice && !button.Pressed && selected.Length >= _question.MaxSelections);
        }

        if (_input == null)
            return;

        _input.Editable = enabled && !sending;
        if (!enabled && _input.TextLength != 0)
        {
            _input.TextRope = new Rope.Leaf("");
            _input.SelectionStart = _input.CursorPosition = default;
            CountText();
        }
    }
}
