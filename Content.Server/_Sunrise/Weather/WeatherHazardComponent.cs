using Content.Shared.EntityEffects;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Weather;

/// <summary>
/// Делает погоду опасной. Вешается на сущность погоды рядом с WeatherStatusEffect.
/// Действует на живых игроков, которые стоят под открытым небом.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(WeatherHazardSystem))]
public sealed partial class WeatherHazardComponent : Component
{
    /// <summary>
    /// Как часто погода действует на людей.
    /// </summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Что погода делает с человеком за один раз.
    /// Масштаб эффектов равен силе погоды от 0 до 1, умноженной на множитель защиты человека.
    /// </summary>
    [DataField(required: true)]
    public EntityEffect[] Effects = default!;

    /// <summary>
    /// Когда погода подействует в следующий раз.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTick;
}
