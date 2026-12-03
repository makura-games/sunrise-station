namespace Content.Shared._Sunrise.Light;

/// <summary>Позволяет политике окружения скорректировать цвет штатного светильника.</summary>
[ByRefEvent]
public record struct SunriseLightColorEvent(Color Color);
