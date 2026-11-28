namespace Content.Shared._Sunrise.CollectiveMind;

/// <summary>
/// Запрос к необязательному поставщику акцента для побочного шёпота канала.
/// </summary>
[ByRefEvent]
public record struct CollectiveMindTransformWhisperEvent(string Accent, string Message);
