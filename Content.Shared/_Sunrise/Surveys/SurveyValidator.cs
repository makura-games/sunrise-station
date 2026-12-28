using System.Linq;

namespace Content.Shared._Sunrise.Surveys;

public static class SurveyValidator
{
    /// <summary>Учитываются только доступные и корректно заполненные предыдущие вопросы.</summary>
    public static bool Matches(SurveyCondition? rule, IReadOnlyDictionary<string, string[]> active)
    {
        if (rule == null)
            return true;

        if (rule.Operator == SurveyOperator.All)
            return rule.Children.All(child => Matches(child, active));

        if (rule.Operator == SurveyOperator.Any)
            return rule.Children.Any(child => Matches(child, active));

        if (!active.TryGetValue(rule.Question, out var values))
            return rule.Operator == SurveyOperator.NotAnswered;

        return rule.Operator switch
        {
            SurveyOperator.Answered => true,
            SurveyOperator.Eq or SurveyOperator.Contains => values.Contains(rule.Value),
            SurveyOperator.Neq or SurveyOperator.NotContains => !values.Contains(rule.Value),
            _ => false,
        };
    }

    public static bool Validate(SurveyDefinition form, SurveyAnswer[] answers, out string[] errors)
    {
        errors = [];
        if (form.Kind == "community" && form.Questions is not [{ Type: not SurveyQuestionType.Text }])
            return false;

        if (answers is not { Length: >= 1 and <= 30 })
            return false;

        var pending = new Dictionary<string, string[]>();
        foreach (var answer in answers)
        {
            if (answer?.Question is not { Length: >= 1 and <= 64 } ||
                answer.Values is not { Length: >= 1 and <= 16 } ||
                !pending.TryAdd(answer.Question, answer.Values))
                return false;
        }

        var active = new Dictionary<string, string[]>();
        var invalid = new List<string>();
        foreach (var question in form.Questions)
        {
            var allowed = Matches(question.VisibleIf, active) && Matches(question.EnabledIf, active);
            if (!pending.Remove(question.Key, out var values))
            {
                if (allowed && question.Required)
                    invalid.Add(question.Key);
                continue;
            }

            if (!allowed || !ValidValues(question, values))
                invalid.Add(question.Key);
            else
                active.Add(question.Key, values);
        }

        errors = invalid.ToArray();
        return pending.Count == 0 && errors.Length == 0;
    }

    private static bool ValidValues(SurveyQuestion question, string[] values)
    {
        if (question.Type == SurveyQuestionType.Bool)
            return values.Length == 1 && values[0] is "true" or "false";

        if (question.Type == SurveyQuestionType.Text)
        {
            if (values.Length != 1 || values[0] is not { Length: <= 4000 } text ||
                string.IsNullOrWhiteSpace(text) || text.Contains('\0'))
                return false;

            // В контракте длина задана в кодовых точках Unicode.
            var length = 0;
            for (var i = 0; i < text.Length; i++)
            {
                if (++length > question.MaxLength)
                    return false;
                if (!char.IsSurrogate(text[i]))
                    continue;
                if (!char.IsSurrogatePair(text, i))
                    return false;
                i++;
            }

            return true;
        }

        return values.Length >= question.MinSelections &&
               values.Length <= question.MaxSelections &&
               values.All(v => v is { Length: <= 64 } && question.Options.Any(option => option.Key == v)) &&
               values.Distinct().Count() == values.Length;
    }
}
