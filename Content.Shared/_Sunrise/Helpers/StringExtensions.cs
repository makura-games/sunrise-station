using System.Text;
using System.Text.RegularExpressions;

namespace Content.Shared._Sunrise.Helpers;

public static class StringExtensions
{
    private static readonly Regex _allowedCharsRegex = new Regex(
        @"[^a-zA-Zа-яА-ЯёЁ0-9\s.,!?;:\-_\(\)\[\]{}""'/\\@#%\^&\*\+=<>]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant
    );

    // Фильтр для удаления одиночных суррогатов и U+FFFE, после него строка валидна и Normalize безопасен.
    private static readonly Regex _invalidNormalizationInputRegex  = new Regex(
        @"[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]|\uFFFE",
        RegexOptions.Compiled | RegexOptions.CultureInvariant
    );

    /// <summary>
    /// Санитизация пользовательского ввода:
    /// - Убирает лишние пробелы по краям
    /// - Убирает одиночные суррогаты и U+FFFE
    /// - Нормализует Unicode
    /// - Убирает недопустимые символы
    /// - Обрезает до maxLength (если задан).
    /// </summary>
    /// <remarks>
    /// Рекомендуется для UI, содержащих LineEdit или подобные возможности передать текст на сервер.
    /// </remarks>
    public static string SanitizeInput(this string? input, int? maxLength = null)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        input = input.Trim();

        input = _invalidNormalizationInputRegex.Replace(input, string.Empty);
        input = input.Normalize(NormalizationForm.FormC);
        input = _allowedCharsRegex.Replace(input, string.Empty);

        if (maxLength.HasValue && input.Length > maxLength.Value)
        {
            var cut = maxLength.Value;

            if (cut > 0 && char.IsHighSurrogate(input[cut - 1]))
                cut--;

            input = input[..cut];
        }

        return input;
    }
}
