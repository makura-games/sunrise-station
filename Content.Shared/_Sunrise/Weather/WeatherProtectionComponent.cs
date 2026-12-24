using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Weather;

/// <summary>
/// Ослабляет действие погоды. На одежде защищает того, кто её надел, на мобе защищает его самого.
/// </summary>
[RegisterComponent, Access(typeof(WeatherProtectionSystem))]
public sealed partial class WeatherProtectionComponent : Component
{
    /// <summary>
    /// Множитель действия каждой погоды: 1 ничего не меняет, 0 защищает полностью.
    /// Множители всех надетых вещей перемножаются.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<EntProtoId, float> Coefficients = new();
}
