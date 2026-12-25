using System.Linq;
using Content.Shared._Sunrise.Surveys;

namespace Content.Client._Sunrise.Surveys;

/// <summary>Ответы и открытая страница одной версии анкеты.</summary>
public sealed class SurveyFormState(SurveyDefinition definition)
{
    public SurveyDefinition Definition { get; } = definition;
    public int Page { get; set; }
    public bool HasAnswers => _answers.Count > 0;

    /// <summary>Опрос подходит к раунду игрока и показывается в начале списка отдельной группой.</summary>
    public bool Relevant { get; set; }
    private readonly Dictionary<string, string[]> _answers = new();
    private readonly Dictionary<string, string[]> _active = new();

    public string[] Values(string key) => _answers.GetValueOrDefault(key) ?? [];

    public void Set(string key, string[] values)
    {
        if (values.Length == 0)
            _answers.Remove(key);
        else
            _answers[key] = values;
    }

    public SurveyAnswer[] Answers() => _answers.Select(pair => new SurveyAnswer(pair.Key, pair.Value)).ToArray();

    /// <summary>Неполный множественный выбор остаётся в форме, но не открывает зависимые вопросы.</summary>
    public bool Refresh(Action<SurveyQuestion, bool, bool> update)
    {
        _active.Clear();
        foreach (var question in Definition.Questions)
        {
            var visible = SurveyValidator.Matches(question.VisibleIf, _active);
            var enabled = visible && SurveyValidator.Matches(question.EnabledIf, _active);
            if (!enabled)
                _answers.Remove(question.Key);
            else if (_answers.TryGetValue(question.Key, out var values) && values.Length >= question.MinSelections)
                _active.Add(question.Key, values);

            update(question, visible, enabled);
        }

        return SurveyValidator.Validate(Definition, Answers(), out _);
    }
}
