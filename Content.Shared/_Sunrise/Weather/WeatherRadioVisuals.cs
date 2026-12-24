using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Weather;

[Serializable, NetSerializable]
public enum WeatherRadioVisuals : byte
{
    Forecast,
}

/// <summary>
/// Что показывает погодный приёмник.
/// </summary>
[Serializable, NetSerializable]
public enum WeatherForecast : byte
{
    /// <summary>
    /// Погоды здесь не бывает, экран не горит.
    /// </summary>
    Silent,

    /// <summary>
    /// Опасная погода ещё не скоро.
    /// </summary>
    Calm,

    /// <summary>
    /// Опасная погода уже близко.
    /// </summary>
    Warning,

    /// <summary>
    /// Опасная погода уже началась.
    /// </summary>
    Storm,
}
