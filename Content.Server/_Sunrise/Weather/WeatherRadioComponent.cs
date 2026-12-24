using Content.Shared._Sunrise.Weather;
using Robust.Shared.Audio;

namespace Content.Server._Sunrise.Weather;

/// <summary>
/// Погодный приёмник, который предупреждает об опасной погоде раньше общего оповещения.
/// </summary>
[RegisterComponent, Access(typeof(WeatherRadioSystem))]
public sealed partial class WeatherRadioComponent : Component
{
    /// <summary>
    /// За сколько до начала опасной погоды приёмник подаёт сигнал.
    /// </summary>
    [DataField]
    public TimeSpan WarningTime = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Сигнал о приближении и о начале опасной погоды.
    /// </summary>
    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");

    /// <summary>
    /// Что сейчас на экране.
    /// </summary>
    [ViewVariables]
    public WeatherForecast Forecast;
}
