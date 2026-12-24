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
    private static readonly Regex _invalidNormalizationInputRegex = new Regex(
        @"[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]|\uFFFE",
        RegexOptions.Compiled | RegexOptions.CultureInvariant
    );

    private const int MaxInputLength = 4096;

    /// <summary>
    /// Санитизация пользовательского ввода:
    /// - Убираем пробелы в начале
    /// - Обрезает до maxLength.
    /// - Убирает одиночные суррогаты и U+FFFE
    /// - Нормализует Unicode
    /// - Убирает недопустимые символы
    /// - Убирает лишние пробелы в конце
    /// </summary>
    /// <remarks>
    /// Рекомендуется для UI, содержащих LineEdit или подобные возможности передать текст на сервер.
    /// </remarks>
    public static string SanitizeInput(this string? input, int? maxLength = MaxInputLength)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        input = input.TrimStart();

        if (maxLength.HasValue && input.Length > maxLength.Value)
            input = input[..maxLength.Value];

        input = _invalidNormalizationInputRegex.Replace(input, string.Empty);
        input = input.Normalize(NormalizationForm.FormC);
        input = _allowedCharsRegex.Replace(input, string.Empty);

        return input.TrimEnd();
    }
}
